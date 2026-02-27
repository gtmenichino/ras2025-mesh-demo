import { useState, useRef, useEffect } from 'react';
import type { Arc, Region, MeshResult } from '../types';

interface Props {
  arcs: Arc[];
  regions: Region[];
  meshes: MeshResult[];
  meshVisibility: Record<string, boolean>;
  vertexVisibility: Record<string, boolean>;
  selectedArcId: string | null;
  selectedRegionId: string | null;
  onSelectArc: (id: string | null) => void;
  onDeleteArc: (id: string) => void;
  onSelectRegion: (id: string | null) => void;
  onToggleMeshVisibility: (meshId: string) => void;
  onToggleVertexVisibility: (meshId: string) => void;
  onDeleteMesh: (meshId: string) => void;
  onDownloadMesh: (meshId: string, type: 'project' | 'v6mesh' | 'perimeter' | 'perimeter-shp') => void;
}

export function TreeView({
  arcs,
  regions,
  meshes,
  meshVisibility,
  vertexVisibility,
  selectedArcId,
  selectedRegionId,
  onSelectArc,
  onDeleteArc,
  onSelectRegion,
  onToggleMeshVisibility,
  onToggleVertexVisibility,
  onDeleteMesh,
  onDownloadMesh,
}: Props) {
  const [downloadDropdownMeshId, setDownloadDropdownMeshId] = useState<string | null>(null);
  const dropdownRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!downloadDropdownMeshId) return;
    const handleClick = (e: MouseEvent) => {
      if (dropdownRef.current && !dropdownRef.current.contains(e.target as Node)) {
        setDownloadDropdownMeshId(null);
      }
    };
    document.addEventListener('mousedown', handleClick);
    return () => document.removeEventListener('mousedown', handleClick);
  }, [downloadDropdownMeshId]);

  return (
    <div
      style={{
        width: 250,
        backgroundColor: '#f5f5f5',
        borderRight: '1px solid #ddd',
        padding: 12,
        overflowY: 'auto',
        fontSize: 13,
      }}
    >
      <Section title="Arcs" count={arcs.length}>
        {arcs.map((arc) => (
          <Item
            key={arc.id}
            label={arc.id}
            detail={`${arc.coordinates.length} pts`}
            selected={arc.id === selectedArcId}
            onClick={() => onSelectArc(arc.id === selectedArcId ? null : arc.id)}
            onDelete={() => onDeleteArc(arc.id)}
          />
        ))}
      </Section>

      <Section title="Regions" count={regions.length}>
        {regions.map((region) => (
          <Item
            key={region.id}
            label={region.id}
            detail={`${region.arcIds.length} arcs`}
            selected={region.id === selectedRegionId}
            onClick={() =>
              onSelectRegion(region.id === selectedRegionId ? null : region.id)
            }
          />
        ))}
      </Section>

      <Section title="Meshes" count={meshes.length}>
        {meshes.map((mesh) => {
          const visible = meshVisibility[mesh.meshId] !== false;
          const verticesOn = vertexVisibility[mesh.meshId] === true;
          const dropdownOpen = downloadDropdownMeshId === mesh.meshId;
          return (
            <div key={mesh.meshId}>
            <div
              style={{
                padding: '4px 8px',
                borderRadius: 4,
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
              }}
            >
              <span style={{ opacity: visible ? 1 : 0.4 }}>{`Mesh-${mesh.meshId}`}</span>
              <span style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                <span style={{ color: '#888', fontSize: 12 }}>{`${mesh.cellCount} cells`}</span>
                <button
                  onClick={(e) => {
                    e.stopPropagation();
                    onToggleMeshVisibility(mesh.meshId);
                  }}
                  title={visible ? 'Hide mesh' : 'Show mesh'}
                  style={{
                    background: 'none',
                    border: 'none',
                    cursor: 'pointer',
                    fontSize: 14,
                    padding: '0 2px',
                    lineHeight: 1,
                    opacity: visible ? 1 : 0.4,
                  }}
                >
                  {'\u{1F441}'}
                </button>
                <div ref={dropdownOpen ? dropdownRef : undefined} style={{ position: 'relative' }}>
                  <button
                    onClick={(e) => {
                      e.stopPropagation();
                      setDownloadDropdownMeshId(dropdownOpen ? null : mesh.meshId);
                    }}
                    title="Download"
                    style={{
                      background: 'none',
                      border: 'none',
                      cursor: 'pointer',
                      fontSize: 13,
                      padding: '0 2px',
                      lineHeight: 1,
                      color: '#555',
                    }}
                  >
                    <svg width="12" height="12" viewBox="0 0 12 12" fill="currentColor">
                      <path d="M6 0v8M6 8l-3-3M6 8l3-3M1 10h10" stroke="currentColor" strokeWidth="1.5" fill="none" strokeLinecap="round" strokeLinejoin="round" />
                    </svg>
                  </button>
                  {dropdownOpen && (
                    <div
                      style={{
                        position: 'absolute',
                        top: '100%',
                        right: 0,
                        marginTop: 4,
                        background: '#34495e',
                        borderRadius: 4,
                        boxShadow: '0 4px 12px rgba(0,0,0,0.3)',
                        overflow: 'hidden',
                        zIndex: 1000,
                        minWidth: 140,
                      }}
                    >
                      <button
                        onClick={(e) => {
                          e.stopPropagation();
                          onDownloadMesh(mesh.meshId, 'project');
                          setDownloadDropdownMeshId(null);
                        }}
                        style={{
                          display: 'block',
                          width: '100%',
                          padding: '8px 16px',
                          background: 'none',
                          color: '#fff',
                          border: 'none',
                          cursor: 'pointer',
                          textAlign: 'left',
                          fontSize: 13,
                        }}
                        onMouseEnter={(e) => (e.currentTarget.style.background = '#4a6785')}
                        onMouseLeave={(e) => (e.currentTarget.style.background = 'none')}
                      >
                        Project (.zip)
                      </button>
                      <button
                        onClick={(e) => {
                          e.stopPropagation();
                          onDownloadMesh(mesh.meshId, 'v6mesh');
                          setDownloadDropdownMeshId(null);
                        }}
                        style={{
                          display: 'block',
                          width: '100%',
                          padding: '8px 16px',
                          background: 'none',
                          color: '#fff',
                          border: 'none',
                          cursor: 'pointer',
                          textAlign: 'left',
                          fontSize: 13,
                        }}
                        onMouseEnter={(e) => (e.currentTarget.style.background = '#4a6785')}
                        onMouseLeave={(e) => (e.currentTarget.style.background = 'none')}
                      >
                        v6.6 Mesh (.hdf)
                      </button>
                      <button
                        onClick={(e) => {
                          e.stopPropagation();
                          onDownloadMesh(mesh.meshId, 'perimeter');
                          setDownloadDropdownMeshId(null);
                        }}
                        style={{
                          display: 'block',
                          width: '100%',
                          padding: '8px 16px',
                          background: 'none',
                          color: '#fff',
                          border: 'none',
                          cursor: 'pointer',
                          textAlign: 'left',
                          fontSize: 13,
                        }}
                        onMouseEnter={(e) => (e.currentTarget.style.background = '#4a6785')}
                        onMouseLeave={(e) => (e.currentTarget.style.background = 'none')}
                      >
                        Perimeter (.geojson)
                      </button>
                      <button
                        onClick={(e) => {
                          e.stopPropagation();
                          onDownloadMesh(mesh.meshId, 'perimeter-shp');
                          setDownloadDropdownMeshId(null);
                        }}
                        style={{
                          display: 'block',
                          width: '100%',
                          padding: '8px 16px',
                          background: 'none',
                          color: '#fff',
                          border: 'none',
                          cursor: 'pointer',
                          textAlign: 'left',
                          fontSize: 13,
                        }}
                        onMouseEnter={(e) => (e.currentTarget.style.background = '#4a6785')}
                        onMouseLeave={(e) => (e.currentTarget.style.background = 'none')}
                      >
                        Perimeter (.shp)
                      </button>
                    </div>
                  )}
                </div>
                <button
                  onClick={(e) => {
                    e.stopPropagation();
                    onDeleteMesh(mesh.meshId);
                  }}
                  title="Delete mesh"
                  style={{
                    background: 'none',
                    border: 'none',
                    color: '#c0392b',
                    cursor: 'pointer',
                    fontSize: 14,
                    padding: '0 2px',
                    lineHeight: 1,
                  }}
                >
                  ×
                </button>
              </span>
            </div>
            <div
              style={{
                padding: '2px 8px 2px 24px',
                display: 'flex',
                alignItems: 'center',
                gap: 6,
                fontSize: 12,
                color: '#666',
              }}
            >
              <span style={{ opacity: verticesOn ? 1 : 0.4 }}>Vertices</span>
              <button
                onClick={(e) => {
                  e.stopPropagation();
                  onToggleVertexVisibility(mesh.meshId);
                }}
                title={verticesOn ? 'Hide vertices' : 'Show vertices'}
                style={{
                  background: 'none',
                  border: 'none',
                  cursor: 'pointer',
                  fontSize: 12,
                  padding: '0 2px',
                  lineHeight: 1,
                  opacity: verticesOn ? 1 : 0.4,
                }}
              >
                {'\u{1F441}'}
              </button>
            </div>
            </div>
          );
        })}
      </Section>
    </div>
  );
}

function Section({ title, count, children }: { title: string; count: number; children: React.ReactNode }) {
  return (
    <div style={{ marginBottom: 16 }}>
      <div style={{ fontWeight: 600, marginBottom: 4, color: '#333' }}>
        {title} ({count})
      </div>
      {children}
    </div>
  );
}

function Item({
  label,
  detail,
  selected,
  onClick,
  onDelete,
}: {
  label: string;
  detail: string;
  selected?: boolean;
  onClick?: () => void;
  onDelete?: () => void;
}) {
  return (
    <div
      onClick={onClick}
      style={{
        padding: '4px 8px',
        cursor: onClick ? 'pointer' : 'default',
        backgroundColor: selected ? '#d0e8ff' : 'transparent',
        borderRadius: 4,
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'center',
      }}
    >
      <span>{label}</span>
      <span style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
        <span style={{ color: '#888', fontSize: 12 }}>{detail}</span>
        {onDelete && (
          <button
            onClick={(e) => {
              e.stopPropagation();
              onDelete();
            }}
            title="Delete arc"
            style={{
              background: 'none',
              border: 'none',
              color: '#c0392b',
              cursor: 'pointer',
              fontSize: 14,
              padding: '0 2px',
              lineHeight: 1,
            }}
          >
            ×
          </button>
        )}
      </span>
    </div>
  );
}
