import type { Arc, ArcMetadata, MeshRegionMetadata, MeshResult, Region, UnitSystem } from '../types';

interface ComputeMeshRequest {
  arcs: { id: string; coordinates: number[][] }[];
  regions: { id: string; arcIds: string[] }[];
  metadata: {
    patchType: string;
    sizeFunction: string;
    constantSize: number;
    secondaryConstantSize: number;
    rotationDegrees: number;
    stretchRate: number;
    multipointPrecision: number;
    sizeTolerance: number;
    recipe: string;
  };
  arcMetadata?: Record<string, ArcMetadata>;
  projectionCode: number;
  unitSystem: string;
}

export async function computeMesh(
  arcs: Arc[],
  regions: Region[],
  metadata: MeshRegionMetadata,
  connectionId: string | null,
  arcMetadata?: Record<string, ArcMetadata>,
  projectionCode?: number,
  unitSystem?: UnitSystem,
): Promise<MeshResult> {
  const request: ComputeMeshRequest = {
    arcs: arcs.map((a) => ({
      id: a.id,
      coordinates: a.coordinates.map(([lng, lat]) => [lng, lat]),
    })),
    regions: regions.map((r) => ({
      id: r.id,
      arcIds: r.arcIds,
    })),
    metadata: {
      patchType: metadata.patchType,
      sizeFunction: metadata.sizeFunction,
      constantSize: metadata.constantSize,
      secondaryConstantSize: metadata.secondaryConstantSize,
      rotationDegrees: metadata.rotationDegrees,
      stretchRate: metadata.stretchRate,
      multipointPrecision: metadata.multipointPrecision,
      sizeTolerance: metadata.sizeTolerance,
      recipe: metadata.recipe,
    },
    arcMetadata: arcMetadata,
    projectionCode: projectionCode ?? 0,
    unitSystem: unitSystem ?? 'US Customary',
  };

  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
  };
  if (connectionId) {
    headers['X-SignalR-ConnectionId'] = connectionId;
  }

  const response = await fetch('/api/mesh/compute', {
    method: 'POST',
    headers,
    body: JSON.stringify(request),
  });

  if (!response.ok) {
    const error = await response.json().catch(() => ({ error: 'Unknown error' }));
    throw new Error(error.error || `Server error: ${response.status}`);
  }

  return response.json();
}

export async function getDefaults(): Promise<{
  metadata: MeshRegionMetadata;
  enumValues: Record<string, string[]>;
}> {
  const response = await fetch('/api/mesh/defaults');
  if (!response.ok) throw new Error('Failed to fetch defaults');
  return response.json();
}
