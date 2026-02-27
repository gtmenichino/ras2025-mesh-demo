import { useEffect, useRef } from 'react';
import { useMap } from 'react-leaflet';
import L from 'leaflet';
import type { FlatCoords } from '../types';

// --- Configuration ---

const GRID_SIZE = 200;
const CHUNK_SIZE = 5000;
const MIN_CELL_PIXEL_SIZE = 2;

// Single hidden scratch canvas for all tile rendering.  Only this canvas holds a
// 2D context; tile elements are <img> tags backed by data-URLs — zero canvas
// contexts on DOM tile nodes, so browser context limits cannot be hit.
const scratch = document.createElement('canvas');
scratch.width = 256;
scratch.height = 256;
const scratchCtx = scratch.getContext('2d')!;

function computePolygonCentroids(flat: FlatCoords): Float64Array {
  const centroids = new Float64Array(flat.count * 2);
  for (let i = 0; i < flat.count; i++) {
    const start = flat.offsets[i];
    const len = flat.lengths[i];
    let lngSum = 0, latSum = 0;
    for (let j = 0; j < len; j++) {
      lngSum += flat.data[start + j * 2];
      latSum += flat.data[start + j * 2 + 1];
    }
    centroids[i * 2] = lngSum / len;
    centroids[i * 2 + 1] = latSum / len;
  }
  return centroids;
}

function computeLineCentroids(flat: FlatCoords): Float64Array {
  const centroids = new Float64Array(flat.count * 2);
  for (let i = 0; i < flat.count; i++) {
    const start = flat.offsets[i];
    const len = flat.lengths[i];
    if (len === 0) continue;
    const mid = Math.floor(len / 2);
    centroids[i * 2] = flat.data[start + mid * 2];
    centroids[i * 2 + 1] = flat.data[start + mid * 2 + 1];
  }
  return centroids;
}

// Compute the max Chebyshev distance from any item's centroid to its farthest
// vertex. Used to expand tile query bounds so items whose centroid is just
// outside a tile boundary — but whose geometry overlaps the tile — are included.
function computeMaxExtent(flat: FlatCoords, centroids: Float64Array): number {
  let maxExtent = 0;
  for (let i = 0; i < flat.count; i++) {
    const cx = centroids[i * 2];
    const cy = centroids[i * 2 + 1];
    const start = flat.offsets[i];
    const len = flat.lengths[i];
    for (let j = 0; j < len; j++) {
      const dx = Math.abs(flat.data[start + j * 2] - cx);
      const dy = Math.abs(flat.data[start + j * 2 + 1] - cy);
      const ext = Math.max(dx, dy);
      if (ext > maxExtent) maxExtent = ext;
    }
  }
  return maxExtent;
}

// --- CSR (Compressed Sparse Row) spatial index ---
// Replaces Map<number, number[]> with typed arrays.
// Direct array indexing replaces Map hashing; eliminates ~40K bucket arrays.

interface CSRSpatialIndex {
  minLng: number;
  minLat: number;
  cellLng: number;
  cellLat: number;
  bucketOffsets: Uint32Array;  // length = GRID_SIZE * GRID_SIZE + 1
  bucketData: Uint32Array;     // length = item count, sorted by bucket
}

function buildCSRIndex(centroids: Float64Array, count: number): CSRSpatialIndex {
  const numBuckets = GRID_SIZE * GRID_SIZE;

  if (count === 0) {
    return {
      minLng: 0, minLat: 0, cellLng: 1, cellLat: 1,
      bucketOffsets: new Uint32Array(numBuckets + 1),
      bucketData: new Uint32Array(0),
    };
  }

  // Compute bounding box
  let minLng = Infinity, maxLng = -Infinity;
  let minLat = Infinity, maxLat = -Infinity;
  for (let i = 0; i < count; i++) {
    const lng = centroids[i * 2];
    const lat = centroids[i * 2 + 1];
    if (lng < minLng) minLng = lng;
    if (lng > maxLng) maxLng = lng;
    if (lat < minLat) minLat = lat;
    if (lat > maxLat) maxLat = lat;
  }

  const pad = 1e-8;
  minLng -= pad; minLat -= pad;
  maxLng += pad; maxLat += pad;

  const cellLng = (maxLng - minLng) / GRID_SIZE;
  const cellLat = (maxLat - minLat) / GRID_SIZE;

  // First pass: count items per bucket
  const bucketCounts = new Uint32Array(numBuckets);
  for (let i = 0; i < count; i++) {
    const lng = centroids[i * 2];
    const lat = centroids[i * 2 + 1];
    const col = Math.min(Math.floor((lng - minLng) / cellLng), GRID_SIZE - 1);
    const row = Math.min(Math.floor((lat - minLat) / cellLat), GRID_SIZE - 1);
    bucketCounts[row * GRID_SIZE + col]++;
  }

  // Prefix sum for offsets
  const bucketOffsets = new Uint32Array(numBuckets + 1);
  for (let i = 0; i < numBuckets; i++) {
    bucketOffsets[i + 1] = bucketOffsets[i] + bucketCounts[i];
  }

  // Second pass: place items
  const bucketData = new Uint32Array(count);
  const insertPos = new Uint32Array(numBuckets);
  for (let i = 0; i < count; i++) {
    const lng = centroids[i * 2];
    const lat = centroids[i * 2 + 1];
    const col = Math.min(Math.floor((lng - minLng) / cellLng), GRID_SIZE - 1);
    const row = Math.min(Math.floor((lat - minLat) / cellLat), GRID_SIZE - 1);
    const bucket = row * GRID_SIZE + col;
    bucketData[bucketOffsets[bucket] + insertPos[bucket]] = i;
    insertPos[bucket]++;
  }

  return { minLng, minLat, cellLng, cellLat, bucketOffsets, bucketData };
}

// Zero-allocation callback iteration over items in bounds
function forEachInBounds(
  index: CSRSpatialIndex,
  west: number, south: number, east: number, north: number,
  callback: (itemIndex: number) => void,
): void {
  const colMin = Math.max(0, Math.floor((west - index.minLng) / index.cellLng));
  const colMax = Math.min(GRID_SIZE - 1, Math.floor((east - index.minLng) / index.cellLng));
  const rowMin = Math.max(0, Math.floor((south - index.minLat) / index.cellLat));
  const rowMax = Math.min(GRID_SIZE - 1, Math.floor((north - index.minLat) / index.cellLat));

  for (let row = rowMin; row <= rowMax; row++) {
    for (let col = colMin; col <= colMax; col++) {
      const bucket = row * GRID_SIZE + col;
      const start = index.bucketOffsets[bucket];
      const end = index.bucketOffsets[bucket + 1];
      for (let i = start; i < end; i++) {
        callback(index.bucketData[i]);
      }
    }
  }
}

// Zero-allocation count of items in bounds
function countInBounds(
  index: CSRSpatialIndex,
  west: number, south: number, east: number, north: number,
): number {
  const colMin = Math.max(0, Math.floor((west - index.minLng) / index.cellLng));
  const colMax = Math.min(GRID_SIZE - 1, Math.floor((east - index.minLng) / index.cellLng));
  const rowMin = Math.max(0, Math.floor((south - index.minLat) / index.cellLat));
  const rowMax = Math.min(GRID_SIZE - 1, Math.floor((north - index.minLat) / index.cellLat));

  let total = 0;
  for (let row = rowMin; row <= rowMax; row++) {
    for (let col = colMin; col <= colMax; col++) {
      const bucket = row * GRID_SIZE + col;
      total += index.bucketOffsets[bucket + 1] - index.bucketOffsets[bucket];
    }
  }
  return total;
}

// --- Tile bounds helper ---

interface TileBounds {
  tileWest: number;
  tileEast: number;
  tileNorth: number;
  tileSouth: number;
  scaleX: number;
  scaleY: number;
}

function computeTileBounds(map: L.Map, coords: L.Coords, tileSize: L.Point): TileBounds {
  const nw = map.unproject(
    L.point(coords.x * tileSize.x, coords.y * tileSize.y),
    coords.z,
  );
  const se = map.unproject(
    L.point((coords.x + 1) * tileSize.x, (coords.y + 1) * tileSize.y),
    coords.z,
  );

  const tileWest = nw.lng;
  const tileEast = se.lng;
  const tileNorth = nw.lat;
  const tileSouth = se.lat;

  return {
    tileWest, tileEast, tileNorth, tileSouth,
    scaleX: tileSize.x / (tileEast - tileWest),
    scaleY: tileSize.y / (tileNorth - tileSouth),
  };
}

// --- Cell Grid Layer ---

interface CellStyle {
  fillColor: string;
  fillOpacity: number;
  strokeColor: string;
  strokeWidth: number;
}

// Inline helper: draw a single cell from flat coords into the current path
function drawCellPath(
  ctx: CanvasRenderingContext2D,
  flat: FlatCoords,
  idx: number,
  tileWest: number, tileNorth: number,
  scaleX: number, scaleY: number,
): void {
  const start = flat.offsets[idx];
  const len = flat.lengths[idx];
  if (len < 3) return;

  ctx.moveTo(
    (flat.data[start] - tileWest) * scaleX,
    (tileNorth - flat.data[start + 1]) * scaleY,
  );
  for (let j = 1; j < len; j++) {
    ctx.lineTo(
      (flat.data[start + j * 2] - tileWest) * scaleX,
      (tileNorth - flat.data[start + j * 2 + 1]) * scaleY,
    );
  }
  ctx.closePath();
}

class MeshCellGridLayer extends L.GridLayer {
  private flat: FlatCoords;
  private style: CellStyle;
  private spatialIndex: CSRSpatialIndex;
  private queryPad: number; // expand query bounds to catch cells at tile edges
  private _pendingRenders = new Map<string, { cancelled: boolean }>();

  constructor(flat: FlatCoords, style: CellStyle, options?: L.GridLayerOptions) {
    super(options);
    this.flat = flat;
    this.style = { ...style };
    const centroids = computePolygonCentroids(this.flat);
    this.spatialIndex = buildCSRIndex(centroids, this.flat.count);
    this.queryPad = computeMaxExtent(this.flat, centroids);
  }

  updateStyle(style: CellStyle): void {
    this.style = { ...style };
  }

  // Two-parameter signature tells Leaflet this tile is async (Function.length === 2).
  // Leaflet waits for `done` callback before showing the tile with fade-in.
  createTile(coords: L.Coords, done: L.DoneCallback): HTMLElement {
    const tileSize = this.getTileSize();
    const bounds = computeTileBounds(this._map, coords, tileSize);

    // Expand query bounds by max cell extent so cells whose centroid is just
    // outside the tile — but whose geometry overlaps it — are still drawn.
    const pad = this.queryPad;
    const qWest = bounds.tileWest - pad;
    const qSouth = bounds.tileSouth - pad;
    const qEast = bounds.tileEast + pad;
    const qNorth = bounds.tileNorth + pad;

    // Count cells in this tile (zero allocation)
    const cellCount = countInBounds(this.spatialIndex, qWest, qSouth, qEast, qNorth);

    if (cellCount === 0) {
      const empty = document.createElement('div');
      done(undefined, empty);
      return empty;
    }

    // Sub-pixel culling: if average cell is < 2px, the perimeter fill already
    // covers the area visually — skip cell rendering entirely.
    const avgCellPixelSize = Math.sqrt((tileSize.x * tileSize.y) / cellCount);
    if (avgCellPixelSize < MIN_CELL_PIXEL_SIZE) {
      const empty = document.createElement('div');
      done(undefined, empty);
      return empty;
    }

    const { flat, spatialIndex } = this;
    const { tileWest, tileNorth, scaleX, scaleY } = bounds;

    if (cellCount <= CHUNK_SIZE) {
      // Sync path: render to shared scratch canvas, then capture as data-URL
      // into an <img> tile — zero canvas contexts on DOM tile elements.
      if (scratch.width !== tileSize.x || scratch.height !== tileSize.y) {
        scratch.width = tileSize.x;
        scratch.height = tileSize.y;
      }
      scratchCtx.clearRect(0, 0, tileSize.x, tileSize.y);

      scratchCtx.fillStyle = this.style.fillColor;
      scratchCtx.globalAlpha = this.style.fillOpacity;
      scratchCtx.strokeStyle = this.style.strokeColor;
      scratchCtx.lineWidth = this.style.strokeWidth;

      scratchCtx.beginPath();
      forEachInBounds(
        spatialIndex, qWest, qSouth, qEast, qNorth,
        (idx) => drawCellPath(scratchCtx, flat, idx, tileWest, tileNorth, scaleX, scaleY),
      );
      scratchCtx.fill();
      scratchCtx.stroke();

      const img = document.createElement('img');
      img.onload = () => done(undefined, img);
      img.onerror = () => done(undefined, img);
      img.src = scratch.toDataURL();
      return img;
    } else {
      // Async path: large tile at low zoom — few tiles visible, well within
      // context limits.  Uses direct 2D context with cancellation support.
      const canvas = document.createElement('canvas');
      canvas.width = tileSize.x;
      canvas.height = tileSize.y;
      const ctx = canvas.getContext('2d');
      if (!ctx) { done(undefined, canvas); return canvas; }

      ctx.fillStyle = this.style.fillColor;
      ctx.globalAlpha = this.style.fillOpacity;
      ctx.strokeStyle = this.style.strokeColor;
      ctx.lineWidth = this.style.strokeWidth;

      const indices = new Uint32Array(cellCount);
      let writeIdx = 0;
      forEachInBounds(
        spatialIndex, qWest, qSouth, qEast, qNorth,
        (idx) => { indices[writeIdx++] = idx; },
      );

      const tileKey = (this as any)._tileCoordsToKey(coords);
      const token = { cancelled: false };
      this._pendingRenders.set(tileKey, token);

      let offset = 0;
      const renderChunk = () => {
        if (token.cancelled) return;

        const end = Math.min(offset + CHUNK_SIZE, writeIdx);
        ctx.beginPath();
        for (let i = offset; i < end; i++) {
          drawCellPath(ctx, flat, indices[i], tileWest, tileNorth, scaleX, scaleY);
        }
        ctx.fill();
        ctx.stroke();
        offset = end;

        if (offset < writeIdx) {
          setTimeout(renderChunk, 0);
        } else {
          this._pendingRenders.delete(tileKey);
          done(undefined, canvas);
        }
      };

      renderChunk();
      return canvas;
    }
  }

  _removeTile(key: string) {
    const token = this._pendingRenders.get(key);
    if (token) {
      token.cancelled = true;
      this._pendingRenders.delete(key);
    }
    (L.GridLayer.prototype as any)._removeTile.call(this, key);
  }
}

// --- Edge Grid Layer ---

interface EdgeStyle {
  strokeColor: string;
  strokeWidth: number;
}

class MeshEdgeGridLayer extends L.GridLayer {
  private flat: FlatCoords;
  private style: EdgeStyle;
  private spatialIndex: CSRSpatialIndex;
  private queryPad: number;

  constructor(flat: FlatCoords, style: EdgeStyle, options?: L.GridLayerOptions) {
    super(options);
    this.flat = flat;
    this.style = { ...style };
    const centroids = computeLineCentroids(this.flat);
    this.spatialIndex = buildCSRIndex(centroids, this.flat.count);
    this.queryPad = computeMaxExtent(this.flat, centroids);
  }

  updateStyle(style: EdgeStyle): void {
    this.style = { ...style };
  }

  createTile(coords: L.Coords, done: L.DoneCallback): HTMLElement {
    const tileSize = this.getTileSize();
    const bounds = computeTileBounds(this._map, coords, tileSize);

    const { flat } = this;
    const { tileWest, tileNorth, scaleX, scaleY } = bounds;

    const pad = this.queryPad;
    const qWest = bounds.tileWest - pad;
    const qSouth = bounds.tileSouth - pad;
    const qEast = bounds.tileEast + pad;
    const qNorth = bounds.tileNorth + pad;

    // Render to shared scratch canvas, capture as data-URL <img>
    if (scratch.width !== tileSize.x || scratch.height !== tileSize.y) {
      scratch.width = tileSize.x;
      scratch.height = tileSize.y;
    }
    scratchCtx.clearRect(0, 0, tileSize.x, tileSize.y);

    scratchCtx.strokeStyle = this.style.strokeColor;
    scratchCtx.lineWidth = this.style.strokeWidth;

    scratchCtx.beginPath();
    forEachInBounds(
      this.spatialIndex, qWest, qSouth, qEast, qNorth,
      (idx) => {
        const start = flat.offsets[idx];
        const len = flat.lengths[idx];
        if (len < 2) return;

        scratchCtx.moveTo(
          (flat.data[start] - tileWest) * scaleX,
          (tileNorth - flat.data[start + 1]) * scaleY,
        );
        for (let j = 1; j < len; j++) {
          scratchCtx.lineTo(
            (flat.data[start + j * 2] - tileWest) * scaleX,
            (tileNorth - flat.data[start + j * 2 + 1]) * scaleY,
          );
        }
      },
    );
    scratchCtx.stroke();

    const img = document.createElement('img');
    img.onload = () => done(undefined, img);
    img.onerror = () => done(undefined, img);
    img.src = scratch.toDataURL();
    return img;
  }
}

// --- React components ---

interface MeshCellTileLayerProps {
  cellFlat: FlatCoords;
  style: CellStyle;
}

export function MeshCellTileLayer({ cellFlat, style }: MeshCellTileLayerProps) {
  const map = useMap();
  const layerRef = useRef<MeshCellGridLayer | null>(null);

  // Rebuild layer only when data changes — spatial index is expensive to construct
  useEffect(() => {
    if (!cellFlat || cellFlat.count === 0) return;

    const layer = new MeshCellGridLayer(cellFlat, style, { noWrap: true, updateWhenZooming: false });
    layerRef.current = layer;
    map.addLayer(layer);
    return () => {
      map.removeLayer(layer);
      layerRef.current = null;
    };
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [map, cellFlat]);

  // Style changes only repaint tiles, no index rebuild
  useEffect(() => {
    if (layerRef.current) {
      layerRef.current.updateStyle(style);
      layerRef.current.redraw();
    }
  }, [style]);

  return null;
}

interface MeshEdgeTileLayerProps {
  edgeFlat: FlatCoords;
  style: EdgeStyle;
}

export function MeshEdgeTileLayer({ edgeFlat, style }: MeshEdgeTileLayerProps) {
  const map = useMap();
  const layerRef = useRef<MeshEdgeGridLayer | null>(null);

  useEffect(() => {
    if (!edgeFlat || edgeFlat.count === 0) return;

    const layer = new MeshEdgeGridLayer(edgeFlat, style, { noWrap: true, updateWhenZooming: false });
    layerRef.current = layer;
    map.addLayer(layer);
    return () => {
      map.removeLayer(layer);
      layerRef.current = null;
    };
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [map, edgeFlat]);

  useEffect(() => {
    if (layerRef.current) {
      layerRef.current.updateStyle(style);
      layerRef.current.redraw();
    }
  }, [style]);

  return null;
}
