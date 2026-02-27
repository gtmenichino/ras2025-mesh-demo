import type { Arc, ArcMetadata, FlatCoords, MeshRegionMetadata, MeshResult, Region, UnitSystem } from '../types';
import { DEFAULT_METADATA } from '../types';
import { projectToEpsg, projectToWgs84, densifyArc, computeDensifyStep } from './projection';
import { computeMeshWasm } from './meshWasm';

const METERS_PER_FOOT = 0.3048;

/**
 * WASM request shape — sent to C# MeshEngineWorker as JSON.
 * Arcs arrive in projected coordinates (not WGS84).
 */
interface WasmMeshRequest {
  arcs: { coordinates: number[][] }[];
  metadata: {
    patchType: string;
    constantSize: number;
    secondaryConstantSize: number;
    rotationDegrees: number;
    stretchRate: number;
    multipointPrecision: number;
    sizeTolerance: number;
  };
  arcMetadata?: ({ enabled: boolean; constantSize: number | null; count: number | null; bias: number | null; constrainStretching: boolean; distanceStraightLine: boolean; areaWeight: number; discretizeMagnetism: number; followExactly: boolean } | null)[];
}

const BINARY_MAGIC = 0x4D455348; // "MESH"
const HEADER_SIZE = 48;

function parseBinaryMesh(buffer: ArrayBuffer): MeshResult {
  const view = new DataView(buffer);

  // --- HEADER ---
  const magic = view.getUint32(0, true);
  if (magic !== BINARY_MAGIC) {
    throw new Error(`Invalid binary mesh magic: 0x${magic.toString(16)}`);
  }
  // const version = view.getUint32(4, true); // reserved for future use

  // meshId: 8 ASCII bytes, null-padded
  const idBytes = new Uint8Array(buffer, 8, 8);
  let meshId = '';
  for (let i = 0; i < 8 && idBytes[i] !== 0; i++) {
    meshId += String.fromCharCode(idBytes[i]);
  }

  const cellCount = view.getUint32(16, true);
  const edgeCount = view.getUint32(20, true);
  const vertexCount = view.getUint32(24, true);
  const perimPtCnt = view.getUint32(28, true);
  const totalCellPts = view.getUint32(32, true);
  const totalEdgePts = view.getUint32(36, true);

  let offset = HEADER_SIZE;

  // --- CELLS SECTION ---
  // Cell lengths: Uint16Array[cellCount]
  const cellLengths = new Uint16Array(buffer, offset, cellCount);
  offset += cellCount * 2;
  // Pad to 8-byte alignment
  offset = align8(offset);
  // Cell coords: Float64Array[totalCellPts * 2]
  const cellCoords = new Float64Array(buffer, offset, totalCellPts * 2);
  offset += totalCellPts * 2 * 8;

  // Compute cell offsets from lengths (prefix sum)
  const cellOffsets = new Uint32Array(cellCount);
  let pos = 0;
  for (let i = 0; i < cellCount; i++) {
    cellOffsets[i] = pos;
    pos += cellLengths[i] * 2; // *2 because interleaved lng,lat
  }

  const cellFlat: FlatCoords = {
    data: cellCoords,
    offsets: cellOffsets,
    lengths: cellLengths,
    count: cellCount,
  };

  // --- EDGES SECTION ---
  const edgeLengths = new Uint16Array(buffer, offset, edgeCount);
  offset += edgeCount * 2;
  offset = align8(offset);
  const edgeCoords = new Float64Array(buffer, offset, totalEdgePts * 2);
  offset += totalEdgePts * 2 * 8;

  const edgeOffsets = new Uint32Array(edgeCount);
  pos = 0;
  for (let i = 0; i < edgeCount; i++) {
    edgeOffsets[i] = pos;
    pos += edgeLengths[i] * 2;
  }

  const edgeFlat: FlatCoords = {
    data: edgeCoords,
    offsets: edgeOffsets,
    lengths: edgeLengths,
    count: edgeCount,
  };

  // --- VERTICES SECTION ---
  const vertexPoints = new Float64Array(buffer, offset, vertexCount * 2);
  offset += vertexCount * 2 * 8;

  // --- PERIMETER SECTION ---
  let perimeterRing: Float64Array | null = null;
  if (perimPtCnt > 0) {
    perimeterRing = new Float64Array(buffer, offset, perimPtCnt * 2);
  }

  return {
    meshId,
    cellCount,
    faceCount: edgeCount,
    facePointCount: vertexCount,
    cellFlat,
    edgeFlat,
    vertexPoints,
    perimeterRing,
  };
}

function align8(offset: number): number {
  const remainder = offset % 8;
  return remainder === 0 ? offset : offset + (8 - remainder);
}

/**
 * Reprojects all coordinate arrays in a binary mesh buffer from projected CRS to WGS84.
 * Modifies the Float64Array views in-place for zero-copy efficiency.
 */
async function reprojectMeshToWgs84(result: MeshResult, epsgCode: number): Promise<void> {
  // Collect all unique projected coordinates that need reprojection
  const allCoords: [number, number][] = [];

  // Cell coordinates
  for (let i = 0; i < result.cellFlat.count; i++) {
    const off = result.cellFlat.offsets[i];
    const len = result.cellFlat.lengths[i];
    for (let j = 0; j < len; j++) {
      allCoords.push([
        result.cellFlat.data[off + j * 2],
        result.cellFlat.data[off + j * 2 + 1],
      ]);
    }
  }
  // Edge coordinates
  for (let i = 0; i < result.edgeFlat.count; i++) {
    const off = result.edgeFlat.offsets[i];
    const len = result.edgeFlat.lengths[i];
    for (let j = 0; j < len; j++) {
      allCoords.push([
        result.edgeFlat.data[off + j * 2],
        result.edgeFlat.data[off + j * 2 + 1],
      ]);
    }
  }
  // Vertex coordinates
  const vertexCount = result.vertexPoints.length / 2;
  for (let i = 0; i < vertexCount; i++) {
    allCoords.push([result.vertexPoints[i * 2], result.vertexPoints[i * 2 + 1]]);
  }
  // Perimeter coordinates
  if (result.perimeterRing) {
    const perimCount = result.perimeterRing.length / 2;
    for (let i = 0; i < perimCount; i++) {
      allCoords.push([result.perimeterRing[i * 2], result.perimeterRing[i * 2 + 1]]);
    }
  }

  // Batch reproject all coordinates at once
  const wgs84Coords = await projectToWgs84(allCoords, epsgCode);

  // Write reprojected coordinates back into the typed arrays
  let idx = 0;

  // Cells
  for (let i = 0; i < result.cellFlat.count; i++) {
    const off = result.cellFlat.offsets[i];
    const len = result.cellFlat.lengths[i];
    for (let j = 0; j < len; j++) {
      result.cellFlat.data[off + j * 2] = wgs84Coords[idx][0];
      result.cellFlat.data[off + j * 2 + 1] = wgs84Coords[idx][1];
      idx++;
    }
  }

  // Edges
  for (let i = 0; i < result.edgeFlat.count; i++) {
    const off = result.edgeFlat.offsets[i];
    const len = result.edgeFlat.lengths[i];
    for (let j = 0; j < len; j++) {
      result.edgeFlat.data[off + j * 2] = wgs84Coords[idx][0];
      result.edgeFlat.data[off + j * 2 + 1] = wgs84Coords[idx][1];
      idx++;
    }
  }

  // Vertices
  for (let i = 0; i < vertexCount; i++) {
    result.vertexPoints[i * 2] = wgs84Coords[idx][0];
    result.vertexPoints[i * 2 + 1] = wgs84Coords[idx][1];
    idx++;
  }

  // Perimeter
  if (result.perimeterRing) {
    const perimCount = result.perimeterRing.length / 2;
    for (let i = 0; i < perimCount; i++) {
      result.perimeterRing[i * 2] = wgs84Coords[idx][0];
      result.perimeterRing[i * 2 + 1] = wgs84Coords[idx][1];
      idx++;
    }
  }
}

/**
 * Computes a mesh using the WASM engine running in a Web Worker.
 *
 * Flow:
 * 1. Densify arc coordinates (Haversine-based) in WGS84
 * 2. Project densified arcs from WGS84 to user CRS via proj4js
 * 3. Apply unit conversion (if US Customary: multiply sizes by 0.3048)
 * 4. Send projected arcs + metadata to WASM
 * 5. Receive binary result (in projected CRS)
 * 6. Parse binary using parseBinaryMesh() (unchanged)
 * 7. Reproject mesh coordinates back to WGS84 via proj4js
 */
export async function computeMesh(
  arcs: Arc[],
  regions: Region[],
  metadata: MeshRegionMetadata,
  _connectionId: string | null,
  arcMetadata?: Record<string, ArcMetadata>,
  projectionCode?: number,
  unitSystem?: UnitSystem,
  onProgress?: (message: string) => void,
): Promise<MeshResult> {
  const t0 = performance.now();
  const epsgCode = projectionCode ?? 3857;
  const units = unitSystem ?? 'US Customary';
  const convertToMeters = units === 'US Customary';
  const sizeFactor = convertToMeters ? METERS_PER_FOOT : 1;

  onProgress?.(`Starting mesh generation with ${arcs.length} arcs (EPSG:${epsgCode})...`);

  // Reorder arcs from draw order to chain order using region.ArcIds
  const region = regions[0];
  const arcLookup = new Map(arcs.map((a) => [a.id, a]));
  const orderedArcs = region.arcIds.map((id) => arcLookup.get(id)!);

  // Compute densification step
  const densifyStep = computeDensifyStep(metadata.constantSize, units);

  onProgress?.('Projecting and densifying arc coordinates...');

  // Densify arcs in WGS84, then project to user CRS
  const projectedArcs: number[][][] = [];
  for (const arc of orderedArcs) {
    const densified = densifyArc(arc.coordinates, densifyStep);
    const projected = await projectToEpsg(densified, epsgCode);
    projectedArcs.push(projected.map(([x, y]) => [x, y]));
  }

  // Build per-arc metadata in chain order
  let orderedArcMeta: WasmMeshRequest['arcMetadata'];
  if (arcMetadata) {
    orderedArcMeta = region.arcIds.map((id) => {
      const dto = arcMetadata[id];
      if (!dto || !dto.enabled) return null;
      return {
        enabled: true,
        constantSize: dto.constantSize != null ? dto.constantSize * sizeFactor : null,
        count: dto.count,
        bias: dto.bias,
        constrainStretching: dto.constrainStretching,
        distanceStraightLine: dto.distanceStraightLine,
        areaWeight: dto.areaWeight ?? 0,
        discretizeMagnetism: dto.discretizeMagnetism ?? 0.1,
        followExactly: dto.followExactly,
      };
    });
  }

  // Build WASM request (coordinates are in projected CRS, no reprojection needed in C#)
  const wasmRequest: WasmMeshRequest = {
    arcs: projectedArcs.map((coords) => ({ coordinates: coords })),
    metadata: {
      patchType: metadata.patchType,
      constantSize: metadata.constantSize * sizeFactor,
      secondaryConstantSize: metadata.secondaryConstantSize * sizeFactor,
      rotationDegrees: metadata.rotationDegrees,
      stretchRate: metadata.stretchRate,
      multipointPrecision: metadata.multipointPrecision,
      sizeTolerance: metadata.sizeTolerance,
    },
    arcMetadata: orderedArcMeta,
  };

  onProgress?.('Sending to WASM mesh engine...');

  // Send to WASM worker
  const buffer = await computeMeshWasm(JSON.stringify(wasmRequest), onProgress);

  onProgress?.('Parsing binary mesh result...');

  // Parse binary (coordinates are still in projected CRS)
  const result = parseBinaryMesh(buffer);

  onProgress?.('Reprojecting mesh to WGS84...');

  // Reproject all mesh coordinates from projected CRS to WGS84
  await reprojectMeshToWgs84(result, epsgCode);

  const elapsed = ((performance.now() - t0) / 1000).toFixed(1);
  onProgress?.(`Mesh complete: ${result.cellCount} cells, ${result.faceCount} faces (${elapsed}s total)`);

  return result;
}

/**
 * Computes a mesh via the server-side .NET API.
 *
 * The server handles densification, projection, and unit conversion internally.
 * Progress is streamed back via SignalR (handled by useSignalR hook).
 * The client just sends WGS84 coordinates and metadata.
 */
export async function computeMeshServer(
  arcs: Arc[],
  regions: Region[],
  metadata: MeshRegionMetadata,
  connectionId: string | null,
  arcMetadata?: Record<string, ArcMetadata>,
  projectionCode?: number,
  unitSystem?: UnitSystem,
): Promise<MeshResult> {
  const region = regions[0];

  const body = {
    Arcs: arcs.map((a) => ({
      Id: a.id,
      Coordinates: a.coordinates.map(([lng, lat]) => [lng, lat]),
    })),
    Regions: [{ Id: region.id, ArcIds: region.arcIds }],
    Metadata: {
      PatchType: metadata.patchType,
      ConstantSize: metadata.constantSize,
      SecondaryConstantSize: metadata.secondaryConstantSize,
      RotationDegrees: metadata.rotationDegrees,
      StretchRate: metadata.stretchRate,
      MultipointPrecision: metadata.multipointPrecision,
      SizeTolerance: metadata.sizeTolerance,
    },
    ArcMetadata: arcMetadata
      ? Object.fromEntries(
          Object.entries(arcMetadata).map(([id, m]) => [
            id,
            {
              Enabled: m.enabled,
              ConstantSize: m.constantSize,
              Count: m.count,
              Bias: m.bias,
              ConstrainStretching: m.constrainStretching,
              DistanceStraightLine: m.distanceStraightLine,
              AreaWeight: m.areaWeight,
              DiscretizeMagnetism: m.discretizeMagnetism,
              FollowExactly: m.followExactly,
            },
          ]),
        )
      : undefined,
    ProjectionCode: projectionCode ?? 3857,
    UnitSystem: unitSystem ?? 'US Customary',
  };

  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    Accept: 'application/octet-stream',
  };
  if (connectionId) {
    headers['X-SignalR-ConnectionId'] = connectionId;
  }

  const response = await fetch('/api/mesh/compute', {
    method: 'POST',
    headers,
    body: JSON.stringify(body),
  });

  if (!response.ok) {
    const err = await response.json().catch(() => ({ error: 'Server computation failed' }));
    throw new Error(err.error || `Server returned ${response.status}`);
  }

  const buffer = await response.arrayBuffer();
  return parseBinaryMesh(buffer);
}

/**
 * Returns hardcoded defaults (no server needed).
 */
export function getDefaults(): {
  metadata: MeshRegionMetadata;
  enumValues: Record<string, string[]>;
} {
  return {
    metadata: { ...DEFAULT_METADATA },
    enumValues: {
      PatchType: ['TrianglePaver', 'Quad'],
      SizeFunction: ['Constant'],
    },
  };
}
