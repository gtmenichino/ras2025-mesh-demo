import { useState, useEffect, useRef, useCallback } from 'react';
import { searchProjectionsByName, searchProjectionsByLocation, getProjectionByCode } from '../services/projectionApi';
import type { ProjectionInfo, UnitSystem } from '../types';

type Tab = 'name' | 'location' | 'code';

interface Props {
  selectedProjection: ProjectionInfo | null;
  pendingLocationPick: { lat: number; lng: number } | null;
  unitSystem: UnitSystem;
  onSelect: (projection: ProjectionInfo | null) => void;
  onStartPickLocation: () => void;
  onStopPickLocation: () => void;
  onLocationPickHandled: () => void;
  onUnitSystemChange: (unitSystem: UnitSystem) => void;
}

export function ProjectionStatusBar({
  selectedProjection,
  pendingLocationPick,
  unitSystem,
  onSelect,
  onStartPickLocation,
  onStopPickLocation,
  onLocationPickHandled,
  onUnitSystemChange,
}: Props) {
  const [isOpen, setIsOpen] = useState(false);
  const [activeTab, setActiveTab] = useState<Tab>('name');
  const [results, setResults] = useState<ProjectionInfo[]>([]);
  const [loading, setLoading] = useState(false);
  const [nameQuery, setNameQuery] = useState('');
  const [codeQuery, setCodeQuery] = useState('');
  const [error, setError] = useState<string | null>(null);
  const containerRef = useRef<HTMLDivElement>(null);
  const debounceRef = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  // Close dropdown on outside click (but not while picking a location on the map)
  useEffect(() => {
    if (!isOpen) return;
    const handleClick = (e: MouseEvent) => {
      if (activeTab === 'location') return;
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setIsOpen(false);
        onStopPickLocation();
      }
    };
    document.addEventListener('mousedown', handleClick);
    return () => document.removeEventListener('mousedown', handleClick);
  }, [isOpen, activeTab, onStopPickLocation]);

  // Debounced name search
  useEffect(() => {
    if (activeTab !== 'name') return;
    if (nameQuery.length < 2) {
      setResults([]);
      return;
    }
    clearTimeout(debounceRef.current);
    debounceRef.current = setTimeout(async () => {
      setLoading(true);
      setError(null);
      try {
        const data = await searchProjectionsByName(nameQuery);
        setResults(data);
      } catch {
        setError('Search failed');
      } finally {
        setLoading(false);
      }
    }, 300);
    return () => clearTimeout(debounceRef.current);
  }, [nameQuery, activeTab]);

  // Handle pending location pick
  useEffect(() => {
    if (!pendingLocationPick) return;
    setLoading(true);
    setError(null);
    searchProjectionsByLocation(pendingLocationPick.lat, pendingLocationPick.lng)
      .then((data) => setResults(data))
      .catch(() => setError('Location search failed'))
      .finally(() => {
        setLoading(false);
        onLocationPickHandled();
      });
  }, [pendingLocationPick, onLocationPickHandled]);

  const handleTabChange = useCallback((tab: Tab) => {
    setActiveTab(tab);
    setResults([]);
    setError(null);
    if (tab === 'location') {
      onStartPickLocation();
    } else {
      onStopPickLocation();
    }
  }, [onStartPickLocation, onStopPickLocation]);

  const handleCodeLookup = useCallback(async () => {
    const num = parseInt(codeQuery, 10);
    if (isNaN(num) || num <= 0) {
      setError('Enter a valid EPSG code');
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const result = await getProjectionByCode(num);
      setResults(result ? [result] : []);
      if (!result) setError(`No projected CRS found for EPSG:${num}`);
    } catch {
      setError('Lookup failed');
    } finally {
      setLoading(false);
    }
  }, [codeQuery]);

  const handleSelectResult = useCallback((proj: ProjectionInfo) => {
    onSelect(proj);
    setIsOpen(false);
    onStopPickLocation();
  }, [onSelect, onStopPickLocation]);

  const statusText = selectedProjection
    ? `${selectedProjection.authName}:${selectedProjection.code} — ${selectedProjection.name}`
    : 'No projection selected';

  return (
    <div ref={containerRef} style={{ position: 'relative' }}>
      {/* Dropdown (opens upward) */}
      {isOpen && (
        <div style={{
          position: 'absolute',
          bottom: '100%',
          left: 0,
          right: 0,
          background: '#1e1e1e',
          border: '1px solid #444',
          borderBottom: 'none',
          zIndex: 1000,
        }}>
          {/* Tabs */}
          <div style={{ display: 'flex', borderBottom: '1px solid #444' }}>
            {(['name', 'location', 'code'] as Tab[]).map((tab) => (
              <button
                key={tab}
                onClick={() => handleTabChange(tab)}
                style={{
                  flex: 1,
                  padding: '6px 8px',
                  background: activeTab === tab ? '#2d2d2d' : 'transparent',
                  color: activeTab === tab ? '#fff' : '#999',
                  border: 'none',
                  borderBottom: activeTab === tab ? '2px solid #3498db' : '2px solid transparent',
                  cursor: 'pointer',
                  fontSize: '12px',
                  fontFamily: 'inherit',
                }}
              >
                {tab === 'name' ? 'By Name' : tab === 'location' ? 'By Location' : 'By Code'}
              </button>
            ))}
          </div>

          {/* Tab content */}
          <div style={{ padding: '8px' }}>
            {activeTab === 'name' && (
              <input
                type="text"
                placeholder="Search by name (min 2 chars)..."
                value={nameQuery}
                onChange={(e) => setNameQuery(e.target.value)}
                autoFocus
                style={{
                  width: '100%',
                  padding: '6px 8px',
                  background: '#2d2d2d',
                  color: '#fff',
                  border: '1px solid #555',
                  borderRadius: '3px',
                  fontSize: '12px',
                  boxSizing: 'border-box',
                  outline: 'none',
                }}
              />
            )}

            {activeTab === 'location' && (
              <div style={{ color: '#aaa', fontSize: '12px', textAlign: 'center', padding: '4px 0' }}>
                Click on the map to find projections for that location
              </div>
            )}

            {activeTab === 'code' && (
              <div style={{ display: 'flex', gap: '4px' }}>
                <input
                  type="text"
                  placeholder="EPSG code (e.g. 2226)"
                  value={codeQuery}
                  onChange={(e) => setCodeQuery(e.target.value)}
                  onKeyDown={(e) => { if (e.key === 'Enter') handleCodeLookup(); }}
                  autoFocus
                  style={{
                    flex: 1,
                    padding: '6px 8px',
                    background: '#2d2d2d',
                    color: '#fff',
                    border: '1px solid #555',
                    borderRadius: '3px',
                    fontSize: '12px',
                    outline: 'none',
                  }}
                />
                <button
                  onClick={handleCodeLookup}
                  style={{
                    padding: '6px 12px',
                    background: '#3498db',
                    color: '#fff',
                    border: 'none',
                    borderRadius: '3px',
                    cursor: 'pointer',
                    fontSize: '12px',
                  }}
                >
                  Look Up
                </button>
              </div>
            )}
          </div>

          {/* Loading / Error */}
          {loading && (
            <div style={{ color: '#aaa', fontSize: '12px', textAlign: 'center', padding: '8px' }}>
              Searching...
            </div>
          )}
          {error && (
            <div style={{ color: '#e74c3c', fontSize: '12px', textAlign: 'center', padding: '8px' }}>
              {error}
            </div>
          )}

          {/* Results */}
          {results.length > 0 && (
            <div style={{
              maxHeight: '280px',
              overflowY: 'auto',
              borderTop: '1px solid #333',
            }}>
              {results.map((proj) => (
                <div
                  key={`${proj.authName}:${proj.code}`}
                  onClick={() => handleSelectResult(proj)}
                  style={{
                    padding: '6px 8px',
                    cursor: 'pointer',
                    borderBottom: '1px solid #2a2a2a',
                    fontSize: '12px',
                  }}
                  onMouseEnter={(e) => (e.currentTarget.style.background = '#2d2d2d')}
                  onMouseLeave={(e) => (e.currentTarget.style.background = 'transparent')}
                >
                  <div style={{ color: '#fff' }}>{proj.name}</div>
                  <div style={{ color: '#888', fontSize: '11px' }}>
                    {proj.authName}:{proj.code} — {proj.areaName}
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}

      {/* Status bar */}
      <div
        style={{
          height: '32px',
          background: '#2c3e50',
          color: '#ccc',
          display: 'flex',
          alignItems: 'center',
          padding: '0 12px',
          fontSize: '12px',
          cursor: 'pointer',
          userSelect: 'none',
          borderTop: '1px solid #444',
        }}
        onClick={() => setIsOpen(!isOpen)}
      >
        <span style={{ marginRight: '8px', color: '#3498db', fontWeight: 600 }}>CRS</span>
        <span style={{ flex: 1, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
          {statusText}
        </span>
        {!selectedProjection && (
          <span style={{ color: '#7f8c8d', fontSize: '11px', marginRight: '4px' }}>Click to set</span>
        )}
        {selectedProjection && (
          <button
            onClick={(e) => {
              e.stopPropagation();
              onSelect(null);
            }}
            style={{
              background: 'none',
              border: 'none',
              color: '#888',
              cursor: 'pointer',
              fontSize: '14px',
              padding: '0 4px',
              lineHeight: 1,
            }}
            title="Clear projection"
          >
            ×
          </button>
        )}

        <div style={{ width: '1px', height: '16px', background: '#555', margin: '0 10px' }} />

        <span style={{ marginRight: '6px', color: '#3498db', fontWeight: 600 }}>Units</span>
        <select
          value={unitSystem}
          onChange={(e) => {
            e.stopPropagation();
            onUnitSystemChange(e.target.value as UnitSystem);
          }}
          onClick={(e) => e.stopPropagation()}
          style={{
            background: '#3a3a3a',
            color: '#ccc',
            border: '1px solid #555',
            borderRadius: '3px',
            fontSize: '11px',
            padding: '2px 4px',
            cursor: 'pointer',
            outline: 'none',
          }}
        >
          <option value="US Customary">US Customary</option>
          <option value="SI">SI</option>
        </select>
      </div>
    </div>
  );
}
