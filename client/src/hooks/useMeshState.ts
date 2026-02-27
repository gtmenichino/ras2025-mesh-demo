import { useReducer } from 'react';
import type { MeshState, MeshAction } from '../types';

const initialState: MeshState = {
  arcs: [],
  regions: [],
  regionMetadata: {},
  meshes: [],
  meshVisibility: {},
  vertexVisibility: {},
  consoleMessages: [],
  isDrawing: false,
  isMeasuring: false,
  isComputing: false,
  selectedArcId: null,
  selectedRegionId: null,
  arcMetadata: {},
  selectedProjection: null,
  isPickingProjectionLocation: false,
  unitSystem: 'US Customary',
};

function meshReducer(state: MeshState, action: MeshAction): MeshState {
  switch (action.type) {
    case 'ADD_ARC':
      return { ...state, arcs: [...state.arcs, action.arc] };
    case 'REMOVE_ARC': {
      const newArcs = state.arcs.filter((a) => a.id !== action.arcId);
      // Remove regions that referenced this arc, and their metadata
      const removedRegions = state.regions.filter((r) => r.arcIds.includes(action.arcId));
      const removedRegionIds = new Set(removedRegions.map((r) => r.id));
      const newRegions = state.regions.filter((r) => !removedRegionIds.has(r.id));
      const newMetadata = { ...state.regionMetadata };
      for (const id of removedRegionIds) delete newMetadata[id];
      const newArcMetadata = { ...state.arcMetadata };
      delete newArcMetadata[action.arcId];
      return {
        ...state,
        arcs: newArcs,
        regions: newRegions,
        regionMetadata: newMetadata,
        arcMetadata: newArcMetadata,
        selectedArcId: state.selectedArcId === action.arcId ? null : state.selectedArcId,
        selectedRegionId:
          state.selectedRegionId && removedRegionIds.has(state.selectedRegionId)
            ? null
            : state.selectedRegionId,
      };
    }
    case 'ADD_REGION':
      return { ...state, regions: [...state.regions, action.region] };
    case 'SET_REGION_METADATA':
      return {
        ...state,
        regionMetadata: {
          ...state.regionMetadata,
          [action.regionId]: action.metadata,
        },
      };
    case 'ADD_MESH':
      return {
        ...state,
        meshes: [...state.meshes, action.mesh],
        meshVisibility: { ...state.meshVisibility, [action.mesh.meshId]: true },
        vertexVisibility: { ...state.vertexVisibility, [action.mesh.meshId]: false },
      };
    case 'TOGGLE_MESH_VISIBILITY':
      return {
        ...state,
        meshVisibility: {
          ...state.meshVisibility,
          [action.meshId]: !state.meshVisibility[action.meshId],
        },
      };
    case 'TOGGLE_VERTEX_VISIBILITY':
      return {
        ...state,
        vertexVisibility: {
          ...state.vertexVisibility,
          [action.meshId]: !state.vertexVisibility[action.meshId],
        },
      };
    case 'REMOVE_MESH': {
      const newVisibility = { ...state.meshVisibility };
      delete newVisibility[action.meshId];
      const newVertexVisibility = { ...state.vertexVisibility };
      delete newVertexVisibility[action.meshId];
      return {
        ...state,
        meshes: state.meshes.filter((m) => m.meshId !== action.meshId),
        meshVisibility: newVisibility,
        vertexVisibility: newVertexVisibility,
      };
    }
    case 'ADD_CONSOLE_MESSAGE':
      return {
        ...state,
        consoleMessages: [...state.consoleMessages, action.message],
      };
    case 'SET_DRAWING':
      return { ...state, isDrawing: action.isDrawing, isMeasuring: action.isDrawing ? false : state.isMeasuring, isPickingProjectionLocation: action.isDrawing ? false : state.isPickingProjectionLocation };
    case 'SET_MEASURING':
      return { ...state, isMeasuring: action.isMeasuring, isDrawing: action.isMeasuring ? false : state.isDrawing, isPickingProjectionLocation: action.isMeasuring ? false : state.isPickingProjectionLocation };
    case 'SET_COMPUTING':
      return { ...state, isComputing: action.isComputing };
    case 'SELECT_ARC':
      return {
        ...state,
        selectedArcId: action.arcId,
        selectedRegionId: action.arcId != null ? null : state.selectedRegionId,
      };
    case 'SELECT_REGION':
      return {
        ...state,
        selectedRegionId: action.regionId,
        selectedArcId: action.regionId != null ? null : state.selectedArcId,
      };
    case 'SET_ARC_METADATA':
      return {
        ...state,
        arcMetadata: {
          ...state.arcMetadata,
          [action.arcId]: action.metadata,
        },
      };
    case 'SET_PROJECTION':
      return { ...state, selectedProjection: action.projection };
    case 'SET_PICKING_PROJECTION_LOCATION':
      return {
        ...state,
        isPickingProjectionLocation: action.isPicking,
        isDrawing: action.isPicking ? false : state.isDrawing,
        isMeasuring: action.isPicking ? false : state.isMeasuring,
      };
    case 'SET_UNIT_SYSTEM':
      return { ...state, unitSystem: action.unitSystem };
    default:
      return state;
  }
}

export function useMeshState() {
  const [state, dispatch] = useReducer(meshReducer, initialState);
  return { state, dispatch };
}
