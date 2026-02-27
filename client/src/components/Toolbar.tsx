interface Props {
  isDrawing: boolean;
  isComputing: boolean;
  canCompute: boolean;
  hasProjection: boolean;
  onToggleDraw: () => void;
  onComputeWasm: () => void;
  onComputeServer: () => void;
  wasmReady: boolean;
  serverConnected: boolean;
}

export function Toolbar({
  isDrawing,
  isComputing,
  canCompute,
  hasProjection,
  onToggleDraw,
  onComputeWasm,
  onComputeServer,
  wasmReady,
  serverConnected,
}: Props) {
  const wasmEnabled = wasmReady && canCompute && hasProjection && !isComputing;
  const serverEnabled = serverConnected && canCompute && hasProjection && !isComputing;

  return (
    <div
      style={{
        height: 48,
        backgroundColor: '#2c3e50',
        display: 'flex',
        alignItems: 'center',
        padding: '0 16px',
        gap: 12,
        color: '#fff',
      }}
    >
      <span style={{ fontWeight: 600, marginRight: 16 }}>HEC-RAS Mesh Demo</span>

      <button
        onClick={onToggleDraw}
        disabled={!hasProjection}
        title={!hasProjection ? 'Set a projection first' : ''}
        style={{
          padding: '6px 16px',
          backgroundColor: !hasProjection ? '#95a5a6' : isDrawing ? '#e74c3c' : '#3498db',
          color: '#fff',
          border: 'none',
          borderRadius: 4,
          cursor: hasProjection ? 'pointer' : 'not-allowed',
        }}
      >
        {isDrawing ? 'Stop Drawing' : 'Draw Arcs'}
      </button>

      <button
        onClick={onComputeWasm}
        disabled={!wasmEnabled}
        title={
          !hasProjection
            ? 'Set a projection first'
            : !canCompute
              ? 'Draw a closed region first'
              : !wasmReady
                ? 'WASM engine loading...'
                : ''
        }
        style={{
          padding: '6px 16px',
          backgroundColor: wasmEnabled ? '#27ae60' : '#95a5a6',
          color: '#fff',
          border: 'none',
          borderRadius: 4,
          cursor: wasmEnabled ? 'pointer' : 'not-allowed',
        }}
      >
        {isComputing ? 'Computing...' : 'Compute (WASM)'}
      </button>

      <button
        onClick={onComputeServer}
        disabled={!serverEnabled}
        title={
          !hasProjection
            ? 'Set a projection first'
            : !canCompute
              ? 'Draw a closed region first'
              : !serverConnected
                ? 'Server not connected'
                : ''
        }
        style={{
          padding: '6px 16px',
          backgroundColor: serverEnabled ? '#2980b9' : '#95a5a6',
          color: '#fff',
          border: 'none',
          borderRadius: 4,
          cursor: serverEnabled ? 'pointer' : 'not-allowed',
        }}
      >
        {isComputing ? 'Computing...' : 'Compute (Server)'}
      </button>

      <div style={{ flex: 1 }} />

      <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
        <div
          style={{
            width: 10,
            height: 10,
            borderRadius: '50%',
            backgroundColor: wasmReady ? '#2ecc71' : '#e74c3c',
          }}
          title={wasmReady ? 'WASM Engine Ready' : 'WASM Engine Loading...'}
        />
        <span style={{ fontSize: 11, opacity: 0.7 }}>WASM</span>

        <div
          style={{
            width: 10,
            height: 10,
            borderRadius: '50%',
            backgroundColor: serverConnected ? '#2ecc71' : '#e74c3c',
            marginLeft: 8,
          }}
          title={serverConnected ? 'Server Connected' : 'Server Disconnected'}
        />
        <span style={{ fontSize: 11, opacity: 0.7 }}>Server</span>
      </div>
    </div>
  );
}
