interface Props {
  isDrawing: boolean;
  isComputing: boolean;
  canCompute: boolean;
  hasProjection: boolean;
  onToggleDraw: () => void;
  onCompute: () => void;
  connectionStatus: string | null;
}

export function Toolbar({ isDrawing, isComputing, canCompute, hasProjection, onToggleDraw, onCompute, connectionStatus }: Props) {
  const computeEnabled = canCompute && hasProjection && !isComputing;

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
        onClick={onCompute}
        disabled={!computeEnabled}
        title={!hasProjection ? 'Set a projection first' : !canCompute ? 'Draw a closed region first' : ''}
        style={{
          padding: '6px 16px',
          backgroundColor: computeEnabled ? '#27ae60' : '#95a5a6',
          color: '#fff',
          border: 'none',
          borderRadius: 4,
          cursor: computeEnabled ? 'pointer' : 'not-allowed',
        }}
      >
        {isComputing ? 'Computing...' : 'Compute Mesh'}
      </button>

      <div style={{ flex: 1 }} />

      <div
        style={{
          width: 10,
          height: 10,
          borderRadius: '50%',
          backgroundColor: connectionStatus ? '#2ecc71' : '#e74c3c',
        }}
        title={connectionStatus ? 'Connected' : 'Disconnected'}
      />
    </div>
  );
}
