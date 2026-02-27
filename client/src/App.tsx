import { useCallback, useEffect, useRef, useState } from 'react';
import { Toolbar } from './components/Toolbar';
import { TreeView } from './components/TreeView';
import { MapView } from './components/MapView';
import { ConsolePanel } from './components/ConsolePanel';
import { PropertyEditor } from './components/PropertyEditor';
import { ArcPropertyEditor } from './components/ArcPropertyEditor';
import { ProjectionStatusBar } from './components/ProjectionStatusBar';
import { useMeshState } from './hooks/useMeshState';
import { useSignalR } from './hooks/useSignalR';
import { computeMesh, computeMeshServer } from './services/meshApi';
import { initMeshEngine, isEngineReady } from './services/meshWasm';
import { DEFAULT_METADATA, DEFAULT_ARC_METADATA } from './types';
import type { Arc, ArcMetadata, ConsoleMessage, MeshRegionMetadata, ProjectionInfo, UnitSystem } from './types';

let msgCounter = 0;

function makeConsoleMessage(text: string, level: ConsoleMessage['level'] = 'info'): ConsoleMessage {
  return {
    id: `msg-${++msgCounter}`,
    timestamp: new Date(),
    level,
    text,
  };
}

const SNAP_TOLERANCE = 0.0001;

function coordsClose(a: [number, number], b: [number, number]): boolean {
  return Math.abs(a[0] - b[0]) < SNAP_TOLERANCE && Math.abs(a[1] - b[1]) < SNAP_TOLERANCE;
}

function arcStart(arc: Arc): [number, number] {
  return arc.coordinates[0];
}

function arcEnd(arc: Arc): [number, number] {
  return arc.coordinates[arc.coordinates.length - 1];
}

/**
 * Find a closed chain of arcs. Arcs can connect start-to-end or end-to-end
 * (i.e. direction doesn't matter). Returns the arc IDs forming the loop, or null.
 */
function findClosedChain(arcs: Arc[]): string[] | null {
  if (arcs.length < 3) return null;

  // Try starting from each arc
  for (let startIdx = 0; startIdx < arcs.length; startIdx++) {
    const result = buildChain(arcs, startIdx);
    if (result) return result;
  }
  return null;
}

function buildChain(arcs: Arc[], startIdx: number): string[] | null {
  const start = arcs[startIdx];
  const chainOrigin = arcStart(start);
  let currentEnd = arcEnd(start);
  const used = new Set<number>([startIdx]);
  const chain = [start.id];

  for (let step = 0; step < arcs.length; step++) {
    // Check if chain is closed (need at least 3 arcs)
    if (chain.length >= 3 && coordsClose(currentEnd, chainOrigin)) {
      return chain;
    }

    // Find next connecting arc
    let found = false;
    for (let i = 0; i < arcs.length; i++) {
      if (used.has(i)) continue;
      const arc = arcs[i];

      // Arc start connects to current end
      if (coordsClose(currentEnd, arcStart(arc))) {
        chain.push(arc.id);
        currentEnd = arcEnd(arc);
        used.add(i);
        found = true;
        break;
      }
      // Arc end connects to current end (reversed direction)
      if (coordsClose(currentEnd, arcEnd(arc))) {
        chain.push(arc.id);
        currentEnd = arcStart(arc);
        used.add(i);
        found = true;
        break;
      }
    }

    if (!found) break;
  }

  // Final closure check
  if (chain.length >= 3 && coordsClose(currentEnd, chainOrigin)) {
    return chain;
  }
  return null;
}

function App() {
  const { state, dispatch } = useMeshState();
  const arcCounter = useRef(0);
  const stateRef = useRef(state);
  stateRef.current = state;
  const [pendingLocationPick, setPendingLocationPick] = useState<{ lat: number; lng: number } | null>(null);

  const [wasmReady, setWasmReady] = useState(false);

  const addConsole = useCallback(
    (text: string, level: ConsoleMessage['level'] = 'info') => {
      dispatch({ type: 'ADD_CONSOLE_MESSAGE', message: makeConsoleMessage(text, level) });
    },
    [dispatch],
  );

  // Connect to server via SignalR for progress streaming
  const { connectionId } = useSignalR(
    (msg) => addConsole(msg, 'progress'),
    (msg) => addConsole(msg, 'error'),
  );

  // Initialize WASM mesh engine eagerly on mount (ref guard prevents StrictMode double-init)
  const wasmInitStarted = useRef(false);
  useEffect(() => {
    if (wasmInitStarted.current) return;
    wasmInitStarted.current = true;

    addConsole('Loading WASM mesh engine...');
    initMeshEngine((msg) => addConsole(msg))
      .then(() => {
        setWasmReady(true);
        addConsole('WASM mesh engine ready', 'success');
      })
      .catch((err) => {
        addConsole(`WASM engine failed to load: ${err.message}`, 'error');
      });
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  const handleArcCreated = useCallback(
    (coords: [number, number][]) => {
      const arcId = `Arc-${++arcCounter.current}`;
      dispatch({ type: 'ADD_ARC', arc: { id: arcId, coordinates: coords } });
      dispatch({ type: 'SET_ARC_METADATA', arcId, metadata: DEFAULT_ARC_METADATA });
      addConsole(`${arcId} added (${coords.length} vertices)`);

      // Attempt region detection with all arcs including the new one
      const currentState = stateRef.current;
      const allArcs = [...currentState.arcs, { id: arcId, coordinates: coords }];

      // Only check arcs not already in a region
      const regionedArcIds = new Set(currentState.regions.flatMap((r) => r.arcIds));
      const freeArcs = allArcs.filter((a) => !regionedArcIds.has(a.id));

      addConsole(`Checking ${freeArcs.length} free arcs for closed chain...`);
      // Log endpoint info for debugging
      for (const a of freeArcs) {
        const s = a.coordinates[0];
        const e = a.coordinates[a.coordinates.length - 1];
        addConsole(`  ${a.id}: start=[${s[0].toFixed(6)}, ${s[1].toFixed(6)}] end=[${e[0].toFixed(6)}, ${e[1].toFixed(6)}]`);
      }

      const chain = findClosedChain(freeArcs);
      if (chain) {
        // Check if this exact set of arcs already forms a known region
        const existingRegion = currentState.regions.find(
          (r) => r.arcIds.length === chain.length && r.arcIds.every((id) => chain.includes(id)),
        );

        if (!existingRegion) {
          const regionId = `Region-${currentState.regions.length + 1}`;
          dispatch({ type: 'ADD_REGION', region: { id: regionId, arcIds: chain } });
          dispatch({ type: 'SET_REGION_METADATA', regionId, metadata: DEFAULT_METADATA });
          addConsole(`${regionId} detected from ${chain.length} arcs`, 'success');
        }
      } else {
        addConsole('No closed chain found yet');
      }
    },
    [dispatch, addConsole],
  );

  const handleDeleteArc = useCallback(
    (arcId: string) => {
      dispatch({ type: 'REMOVE_ARC', arcId });
      addConsole(`${arcId} deleted`);
    },
    [dispatch, addConsole],
  );

  const handleComputeWasm = useCallback(async () => {
    const currentState = stateRef.current;
    if (currentState.regions.length === 0) {
      addConsole('No regions detected. Draw arcs to form a closed polygon first.', 'error');
      return;
    }
    if (!currentState.selectedProjection) {
      addConsole('No projection selected. Please select a projection first.', 'error');
      return;
    }
    if (!isEngineReady()) {
      addConsole('WASM engine is still loading. Please wait...', 'error');
      return;
    }

    dispatch({ type: 'SET_COMPUTING', isComputing: true });
    addConsole('Starting mesh computation via WASM...');

    const region = currentState.regions[0];
    const metadata = currentState.regionMetadata[region.id] || DEFAULT_METADATA;
    const regionArcs = currentState.arcs.filter((a) => region.arcIds.includes(a.id));

    try {
      const result = await computeMesh(
        regionArcs,
        [region],
        metadata,
        null, // no connectionId needed for WASM
        currentState.arcMetadata,
        currentState.selectedProjection.code,
        currentState.unitSystem,
        (msg) => addConsole(msg, 'progress'),
      );
      dispatch({ type: 'ADD_MESH', mesh: result });
      addConsole(
        `Mesh ${result.meshId} complete: ${result.cellCount} cells, ${result.faceCount} faces`,
        'success',
      );
    } catch (err) {
      addConsole(`Computation failed: ${err instanceof Error ? err.message : 'Unknown error'}`, 'error');
    } finally {
      dispatch({ type: 'SET_COMPUTING', isComputing: false });
    }
  }, [dispatch, addConsole]);

  const handleComputeServer = useCallback(async () => {
    const currentState = stateRef.current;
    if (currentState.regions.length === 0) {
      addConsole('No regions detected. Draw arcs to form a closed polygon first.', 'error');
      return;
    }
    if (!currentState.selectedProjection) {
      addConsole('No projection selected. Please select a projection first.', 'error');
      return;
    }
    if (!connectionId) {
      addConsole('Server not connected. Please wait for SignalR connection...', 'error');
      return;
    }

    dispatch({ type: 'SET_COMPUTING', isComputing: true });
    addConsole('Starting mesh computation via Server...');

    const region = currentState.regions[0];
    const metadata = currentState.regionMetadata[region.id] || DEFAULT_METADATA;
    const regionArcs = currentState.arcs.filter((a) => region.arcIds.includes(a.id));

    try {
      const result = await computeMeshServer(
        regionArcs,
        [region],
        metadata,
        connectionId,
        currentState.arcMetadata,
        currentState.selectedProjection.code,
        currentState.unitSystem,
      );
      dispatch({ type: 'ADD_MESH', mesh: result });
      addConsole(
        `Mesh ${result.meshId} complete: ${result.cellCount} cells, ${result.faceCount} faces`,
        'success',
      );
    } catch (err) {
      addConsole(`Server computation failed: ${err instanceof Error ? err.message : 'Unknown error'}`, 'error');
    } finally {
      dispatch({ type: 'SET_COMPUTING', isComputing: false });
    }
  }, [dispatch, addConsole, connectionId]);

  const handleProjectionSelect = useCallback(
    (projection: ProjectionInfo | null) => {
      dispatch({ type: 'SET_PROJECTION', projection });
      if (projection) {
        addConsole(`Projection set: ${projection.authName}:${projection.code} — ${projection.name}`);
      } else {
        addConsole('Projection cleared');
      }
    },
    [dispatch, addConsole],
  );

  const handleStartPickLocation = useCallback(() => {
    dispatch({ type: 'SET_PICKING_PROJECTION_LOCATION', isPicking: true });
  }, [dispatch]);

  const handleStopPickLocation = useCallback(() => {
    dispatch({ type: 'SET_PICKING_PROJECTION_LOCATION', isPicking: false });
  }, [dispatch]);

  const handleLocationPicked = useCallback((lat: number, lng: number) => {
    setPendingLocationPick({ lat, lng });
  }, []);

  const handleLocationPickHandled = useCallback(() => {
    setPendingLocationPick(null);
  }, []);

  const handleDeleteMesh = useCallback(
    (meshId: string) => {
      dispatch({ type: 'REMOVE_MESH', meshId });
      addConsole(`Mesh ${meshId} deleted`);
    },
    [dispatch, addConsole],
  );

  const handleDownloadMesh = useCallback(
    async (meshId: string, type: 'project' | 'v6mesh' | 'perimeter' | 'perimeter-shp') => {
      const urlMap = {
        project: `/api/mesh/download/project?meshId=${meshId}`,
        v6mesh: `/api/mesh/download/v6mesh?meshId=${meshId}`,
        perimeter: `/api/mesh/download/perimeter?meshId=${meshId}`,
        'perimeter-shp': `/api/mesh/download/perimeter-shp?meshId=${meshId}`,
      };
      const filenameMap = {
        project: 'Project.zip',
        v6mesh: 'Geometry_v6.zip',
        perimeter: 'Perimeter.geojson',
        'perimeter-shp': 'Perimeter_shp.zip',
      };
      const url = urlMap[type];
      const filename = filenameMap[type];
      try {
        const response = await fetch(url);
        if (!response.ok) {
          const err = await response.json().catch(() => ({ error: 'Download failed' }));
          addConsole(err.error || 'Download failed', 'error');
          return;
        }
        const blob = await response.blob();
        const a = document.createElement('a');
        a.href = URL.createObjectURL(blob);
        a.download = filename;
        a.click();
        URL.revokeObjectURL(a.href);
        addConsole(`Downloaded ${filename}`);
      } catch (err) {
        addConsole(`Download failed: ${err instanceof Error ? err.message : 'Unknown error'}`, 'error');
      }
    },
    [addConsole],
  );

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100vh' }}>
      <Toolbar
        isDrawing={state.isDrawing}
        isComputing={state.isComputing}
        canCompute={state.regions.length > 0}
        hasProjection={state.selectedProjection !== null}
        onToggleDraw={() => dispatch({ type: 'SET_DRAWING', isDrawing: !state.isDrawing })}
        onComputeWasm={handleComputeWasm}
        onComputeServer={handleComputeServer}
        wasmReady={wasmReady}
        serverConnected={connectionId !== null}
      />

      <div style={{ display: 'flex', flex: 1, overflow: 'hidden' }}>
        <TreeView
          arcs={state.arcs}
          regions={state.regions}
          meshes={state.meshes}
          meshVisibility={state.meshVisibility}
          vertexVisibility={state.vertexVisibility}
          selectedArcId={state.selectedArcId}
          selectedRegionId={state.selectedRegionId}
          onSelectArc={(id) => dispatch({ type: 'SELECT_ARC', arcId: id })}
          onDeleteArc={handleDeleteArc}
          onSelectRegion={(id) => dispatch({ type: 'SELECT_REGION', regionId: id })}
          onToggleMeshVisibility={(meshId) => dispatch({ type: 'TOGGLE_MESH_VISIBILITY', meshId })}
          onToggleVertexVisibility={(meshId) => dispatch({ type: 'TOGGLE_VERTEX_VISIBILITY', meshId })}
          onDeleteMesh={handleDeleteMesh}
          onDownloadMesh={handleDownloadMesh}
        />

        <div style={{ flex: 1, display: 'flex', flexDirection: 'column' }}>
          <MapView
            arcs={state.arcs}
            regions={state.regions}
            meshes={state.meshes}
            meshVisibility={state.meshVisibility}
            vertexVisibility={state.vertexVisibility}
            isDrawing={state.isDrawing}
            isMeasuring={state.isMeasuring}
            isPickingProjectionLocation={state.isPickingProjectionLocation}
            selectedArcId={state.selectedArcId}
            onArcCreated={handleArcCreated}
            onSelectArc={(id) => dispatch({ type: 'SELECT_ARC', arcId: id })}
            onLocationPicked={handleLocationPicked}
            onToggleMeasure={() => dispatch({ type: 'SET_MEASURING', isMeasuring: !state.isMeasuring })}
            unitSystem={state.unitSystem}
          />
          <ConsolePanel messages={state.consoleMessages} />
        </div>
      </div>

      <ProjectionStatusBar
        selectedProjection={state.selectedProjection}
        pendingLocationPick={pendingLocationPick}
        unitSystem={state.unitSystem}
        onSelect={handleProjectionSelect}
        onStartPickLocation={handleStartPickLocation}
        onStopPickLocation={handleStopPickLocation}
        onLocationPickHandled={handleLocationPickHandled}
        onUnitSystemChange={(u: UnitSystem) => dispatch({ type: 'SET_UNIT_SYSTEM', unitSystem: u })}
      />

      {state.selectedRegionId && (
        <PropertyEditor
          regionId={state.selectedRegionId}
          metadata={state.regionMetadata[state.selectedRegionId] || DEFAULT_METADATA}
          unitSystem={state.unitSystem}
          onApply={(metadata: MeshRegionMetadata) => {
            dispatch({
              type: 'SET_REGION_METADATA',
              regionId: state.selectedRegionId!,
              metadata,
            });
            addConsole(`Updated properties for ${state.selectedRegionId}`);
          }}
          onClose={() => dispatch({ type: 'SELECT_REGION', regionId: null })}
        />
      )}

      {state.selectedArcId && (
        <ArcPropertyEditor
          arcId={state.selectedArcId}
          metadata={state.arcMetadata[state.selectedArcId] || DEFAULT_ARC_METADATA}
          unitSystem={state.unitSystem}
          onApply={(metadata: ArcMetadata) => {
            dispatch({
              type: 'SET_ARC_METADATA',
              arcId: state.selectedArcId!,
              metadata,
            });
            addConsole(`Updated arc properties for ${state.selectedArcId}`);
          }}
          onClose={() => dispatch({ type: 'SELECT_ARC', arcId: null })}
        />
      )}
    </div>
  );
}

export default App;
