export interface Coordinate {
  lng: number;
  lat: number;
}

export interface Arc {
  id: string;
  coordinates: [number, number][]; // [lng, lat][]
}

export interface Region {
  id: string;
  arcIds: string[];
}

export interface MeshRegionMetadata {
  patchType: string;
  sizeFunction: string;
  constantSize: number;
  secondaryConstantSize: number;
  rotationDegrees: number;
  stretchRate: number;
  multipointPrecision: number;
  sizeTolerance: number;
  recipe: string;
}

export interface FlatCoords {
  data: Float64Array;     // interleaved [lng, lat, lng, lat, ...] for all items
  offsets: Uint32Array;   // element index into data where each item starts
  lengths: Uint16Array;   // number of points per item
  count: number;
}

export interface GeoJsonFeature {
  type: 'Feature';
  geometry: {
    type: string;
    coordinates: unknown;
  };
  properties: Record<string, unknown>;
}

export interface GeoJsonFeatureCollection {
  type: 'FeatureCollection';
  features: GeoJsonFeature[];
}

export interface MeshResult {
  meshId: string;
  cellCount: number;
  faceCount: number;
  facePointCount: number;
  cellFlat: FlatCoords;
  edgeFlat: FlatCoords;
  vertexPoints: Float64Array;       // interleaved [lng, lat, ...]
  perimeterRing: Float64Array | null; // interleaved [lng, lat, ...] or null
}

export interface ConsoleMessage {
  id: string;
  timestamp: Date;
  level: 'info' | 'progress' | 'error' | 'success';
  text: string;
}

export interface ProjectionInfo {
  authName: string;
  code: number;
  name: string;
  areaName: string;
  southLat: number;
  northLat: number;
  westLon: number;
  eastLon: number;
}

export type UnitSystem = 'US Customary' | 'SI';

export type MeshAction =
  | { type: 'ADD_ARC'; arc: Arc }
  | { type: 'REMOVE_ARC'; arcId: string }
  | { type: 'ADD_REGION'; region: Region }
  | { type: 'SET_REGION_METADATA'; regionId: string; metadata: MeshRegionMetadata }
  | { type: 'ADD_MESH'; mesh: MeshResult }
  | { type: 'TOGGLE_MESH_VISIBILITY'; meshId: string }
  | { type: 'TOGGLE_VERTEX_VISIBILITY'; meshId: string }
  | { type: 'REMOVE_MESH'; meshId: string }
  | { type: 'ADD_CONSOLE_MESSAGE'; message: ConsoleMessage }
  | { type: 'SET_DRAWING'; isDrawing: boolean }
  | { type: 'SET_MEASURING'; isMeasuring: boolean }
  | { type: 'SET_COMPUTING'; isComputing: boolean }
  | { type: 'SELECT_ARC'; arcId: string | null }
  | { type: 'SELECT_REGION'; regionId: string | null }
  | { type: 'SET_ARC_METADATA'; arcId: string; metadata: ArcMetadata }
  | { type: 'SET_PROJECTION'; projection: ProjectionInfo | null }
  | { type: 'SET_PICKING_PROJECTION_LOCATION'; isPicking: boolean }
  | { type: 'SET_UNIT_SYSTEM'; unitSystem: UnitSystem };

export interface MeshState {
  arcs: Arc[];
  regions: Region[];
  regionMetadata: Record<string, MeshRegionMetadata>;
  meshes: MeshResult[];
  meshVisibility: Record<string, boolean>;
  vertexVisibility: Record<string, boolean>;
  consoleMessages: ConsoleMessage[];
  isDrawing: boolean;
  isMeasuring: boolean;
  isComputing: boolean;
  selectedArcId: string | null;
  selectedRegionId: string | null;
  arcMetadata: Record<string, ArcMetadata>;
  selectedProjection: ProjectionInfo | null;
  isPickingProjectionLocation: boolean;
  unitSystem: UnitSystem;
}

export const DEFAULT_METADATA: MeshRegionMetadata = {
  patchType: 'TrianglePaver',
  sizeFunction: 'Constant',
  constantSize: 100,
  secondaryConstantSize: 100,
  rotationDegrees: 0,
  stretchRate: 0.2,
  multipointPrecision: 1,
  sizeTolerance: 1,
  recipe: 'Default()',
};

export interface ArcMetadata {
  enabled: boolean;
  sizeFunction: string;
  constantSize: number | null;
  count: number | null;
  bias: number | null;
  constrainStretching: boolean;
  distanceStraightLine: boolean;
  areaWeight: number | null;
  discretizeMagnetism: number | null;
  followExactly: boolean;
}

export const DEFAULT_ARC_METADATA: ArcMetadata = {
  enabled: false,
  sizeFunction: 'Constant',
  constantSize: 100,
  count: 10,
  bias: 1,
  constrainStretching: true,
  distanceStraightLine: true,
  areaWeight: 0,
  discretizeMagnetism: 0.1,
  followExactly: true,
};
