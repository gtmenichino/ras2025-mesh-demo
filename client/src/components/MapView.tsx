import { useEffect, useRef, useState, useCallback, useMemo } from 'react';
import { MapContainer, TileLayer, GeoJSON, FeatureGroup, Polyline, ScaleControl, useMapEvents } from 'react-leaflet';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import 'leaflet-draw/dist/leaflet.draw.css';
import 'leaflet-draw';
import type { Arc, MeshResult, Region, UnitSystem } from '../types';
import { MeshCellTileLayer, MeshEdgeTileLayer } from './MeshCanvasTileLayer';

interface Props {
  arcs: Arc[];
  regions: Region[];
  meshes: MeshResult[];
  meshVisibility: Record<string, boolean>;
  vertexVisibility: Record<string, boolean>;
  isDrawing: boolean;
  isMeasuring: boolean;
  isPickingProjectionLocation: boolean;
  selectedArcId: string | null;
  onArcCreated: (coords: [number, number][]) => void;
  onSelectArc: (arcId: string | null) => void;
  onLocationPicked: (lat: number, lng: number) => void;
  onToggleMeasure: () => void;
  unitSystem: UnitSystem;
}

const ARC_COLORS = ['#e74c3c', '#3498db', '#2ecc71', '#f39c12', '#9b59b6', '#1abc9c'];
const SNAP_RADIUS_PX = 15;
const METERS_TO_FEET = 3.28084;

function formatDistance(meters: number, unitSystem: UnitSystem): string {
  if (unitSystem === 'SI') {
    if (meters >= 1000) return `${(meters / 1000).toFixed(2)} km`;
    return `${Math.round(meters)} m`;
  }
  const feet = meters * METERS_TO_FEET;
  if (feet >= 5280) return `${(feet / 5280).toFixed(2)} mi`;
  return `${Math.round(feet)} ft`;
}

function getEndpoints(arcs: Arc[]): L.LatLng[] {
  const pts: L.LatLng[] = [];
  for (const arc of arcs) {
    if (arc.coordinates.length === 0) continue;
    const first = arc.coordinates[0];
    const last = arc.coordinates[arc.coordinates.length - 1];
    pts.push(L.latLng(first[1], first[0]));
    pts.push(L.latLng(last[1], last[0]));
  }
  return pts;
}

function findSnapTarget(map: L.Map, latlng: L.LatLng, endpoints: L.LatLng[]): L.LatLng | null {
  const point = map.latLngToContainerPoint(latlng);
  let closest: L.LatLng | null = null;
  let minDist = SNAP_RADIUS_PX;
  for (const ep of endpoints) {
    const epPoint = map.latLngToContainerPoint(ep);
    const dist = point.distanceTo(epPoint);
    if (dist < minDist) {
      minDist = dist;
      closest = ep;
    }
  }
  return closest;
}

function ZoomTracker({ onZoomChange }: { onZoomChange: (zoom: number) => void }) {
  useMapEvents({
    zoomend: (e) => onZoomChange(e.target.getZoom()),
  });
  return null;
}

export function MapView({ arcs, regions, meshes, meshVisibility, vertexVisibility, isDrawing, isMeasuring, isPickingProjectionLocation, selectedArcId, onArcCreated, onSelectArc, onLocationPicked, onToggleMeasure, unitSystem }: Props) {
  const mapRef = useRef<L.Map | null>(null);
  const [zoomLevel, setZoomLevel] = useState(13);
  const handleZoomChange = useCallback((zoom: number) => setZoomLevel(zoom), []);
  const arcsRef = useRef(arcs);
  arcsRef.current = arcs;
  const onArcCreatedRef = useRef(onArcCreated);
  onArcCreatedRef.current = onArcCreated;
  const unitSystemRef = useRef(unitSystem);
  unitSystemRef.current = unitSystem;

  // Update snap markers whenever arcs change and drawing is active
  const snapMarkersRef = useRef<L.LayerGroup>(new L.LayerGroup());
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !isDrawing) return;

    snapMarkersRef.current.clearLayers();
    for (const arc of arcs) {
      if (arc.coordinates.length === 0) continue;
      const first = arc.coordinates[0];
      const last = arc.coordinates[arc.coordinates.length - 1];
      for (const [lng, lat] of [first, last]) {
        L.circleMarker([lat, lng], {
          radius: 7,
          fillColor: '#ffff00',
          fillOpacity: 0.5,
          color: '#ff9900',
          weight: 2,
        }).addTo(snapMarkersRef.current);
      }
    }
  }, [arcs, isDrawing]);

  // Drawing mode lifecycle — all setup and cleanup in one place
  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;

    if (!isDrawing) return;

    // --- Setup ---
    const drawFeatureGroup = new L.FeatureGroup();
    map.addLayer(drawFeatureGroup);
    map.addLayer(snapMarkersRef.current);

    // Snap indicator — shown when mouse is near an endpoint
    const indicator = L.circleMarker([0, 0], {
      radius: 12,
      fillColor: '#00ff88',
      fillOpacity: 0.3,
      color: '#00ff88',
      weight: 2,
      dashArray: '4 4',
    });

    const onMouseMove = (e: L.LeafletMouseEvent) => {
      const endpoints = getEndpoints(arcsRef.current);
      const target = findSnapTarget(map, e.latlng, endpoints);
      if (target) {
        indicator.setLatLng(target);
        if (!map.hasLayer(indicator)) map.addLayer(indicator);
      } else {
        if (map.hasLayer(indicator)) map.removeLayer(indicator);
      }
    };
    map.on('mousemove', onMouseMove);

    const drawControl = new L.Control.Draw({
      draw: {
        polyline: {
          shapeOptions: { color: '#3498db', weight: 3 },
        },
        polygon: false,
        circle: false,
        circlemarker: false,
        marker: false,
        rectangle: false,
      },
      edit: false as unknown as L.Control.DrawConstructorOptions['edit'],
    });
    map.addControl(drawControl);

    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const onCreated = (e: any) => {
      const layer = e.layer as L.Polyline;
      const latLngs = [...(layer.getLatLngs() as L.LatLng[])];
      const endpoints = getEndpoints(arcsRef.current);

      // Snap first and last vertices to nearby endpoints
      if (latLngs.length > 0) {
        const snapFirst = findSnapTarget(map, latLngs[0], endpoints);
        if (snapFirst) latLngs[0] = snapFirst;
      }
      if (latLngs.length > 1) {
        const snapLast = findSnapTarget(map, latLngs[latLngs.length - 1], endpoints);
        if (snapLast) latLngs[latLngs.length - 1] = snapLast;
      }

      const coords: [number, number][] = latLngs.map((ll) => [ll.lng, ll.lat]);
      onArcCreatedRef.current(coords);
    };
    map.on(L.Draw.Event.CREATED, onCreated);

    // --- Cleanup: remove everything when drawing toggles off or component unmounts ---
    return () => {
      map.off('mousemove', onMouseMove);
      map.off(L.Draw.Event.CREATED, onCreated);
      map.removeControl(drawControl);
      if (map.hasLayer(indicator)) map.removeLayer(indicator);
      if (map.hasLayer(drawFeatureGroup)) map.removeLayer(drawFeatureGroup);
      if (map.hasLayer(snapMarkersRef.current)) map.removeLayer(snapMarkersRef.current);
    };
  }, [isDrawing]);

  // Projection location picking mode
  const onLocationPickedRef = useRef(onLocationPicked);
  onLocationPickedRef.current = onLocationPicked;

  useEffect(() => {
    const map = mapRef.current;
    if (!map || !isPickingProjectionLocation) return;

    const container = map.getContainer();
    container.style.cursor = 'crosshair';

    const onClick = (e: L.LeafletMouseEvent) => {
      onLocationPickedRef.current(e.latlng.lat, e.latlng.lng);
    };
    map.on('click', onClick);

    return () => {
      map.off('click', onClick);
      container.style.cursor = '';
    };
  }, [isPickingProjectionLocation]);

  // Measure tool — click-to-place points, display distances in feet
  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;
    if (!isMeasuring) return;

    const container = map.getContainer();
    container.style.cursor = 'crosshair';
    map.doubleClickZoom.disable();

    const points: L.LatLng[] = [];
    const layerGroup = new L.LayerGroup().addTo(map);
    let polyline: L.Polyline | null = null;
    let locked = false;

    const onClick = (e: L.LeafletMouseEvent) => {
      if (locked) return;
      points.push(e.latlng);

      // Circle marker at point
      L.circleMarker(e.latlng, {
        radius: 5,
        fillColor: '#f39c12',
        fillOpacity: 1,
        color: '#fff',
        weight: 2,
      }).addTo(layerGroup);

      // Update polyline
      if (polyline) polyline.setLatLngs(points);
      else {
        polyline = L.polyline(points, {
          color: '#f39c12',
          weight: 3,
          dashArray: '8 6',
        }).addTo(layerGroup);
      }

      // Segment distance label
      if (points.length >= 2) {
        const prev = points[points.length - 2];
        const curr = points[points.length - 1];
        const segMeters = prev.distanceTo(curr);
        const mid = L.latLng((prev.lat + curr.lat) / 2, (prev.lng + curr.lng) / 2);
        L.marker(mid, {
          icon: L.divIcon({
            className: '',
            html: `<div style="background:#2c3e50;color:#f39c12;padding:2px 6px;border-radius:3px;font-size:12px;white-space:nowrap;font-weight:600">${formatDistance(segMeters, unitSystemRef.current)}</div>`,
            iconAnchor: [0, -8],
          }),
          interactive: false,
        }).addTo(layerGroup);
      }

      // Total distance label at last point
      if (points.length >= 2) {
        // Remove previous total marker (last marker with class 'measure-total')
        layerGroup.eachLayer((l) => {
          if ((l as L.Marker).options && (l as unknown as Record<string, boolean>)._isMeasureTotal) {
            layerGroup.removeLayer(l);
          }
        });
        let totalMeters = 0;
        for (let i = 1; i < points.length; i++) {
          totalMeters += points[i - 1].distanceTo(points[i]);
        }
        const totalMarker = L.marker(points[points.length - 1], {
          icon: L.divIcon({
            className: '',
            html: `<div style="background:#2c3e50;color:#fff;padding:2px 6px;border-radius:3px;font-size:12px;white-space:nowrap;font-weight:600">Total: ${formatDistance(totalMeters, unitSystemRef.current)}</div>`,
            iconAnchor: [0, 16],
          }),
          interactive: false,
        }).addTo(layerGroup);
        (totalMarker as unknown as Record<string, boolean>)._isMeasureTotal = true;
      }
    };

    const onDblClick = () => {
      locked = true;
    };

    map.on('click', onClick);
    map.on('dblclick', onDblClick);

    return () => {
      map.off('click', onClick);
      map.off('dblclick', onDblClick);
      map.removeLayer(layerGroup);
      container.style.cursor = '';
      map.doubleClickZoom.enable();
    };
  }, [isMeasuring]);

  // Stable style objects prevent tile layer + spatial index rebuild on parent re-render
  const cellStyle = useMemo(() => ({
    fillColor: 'rgba(52, 152, 219, 0.2)',
    fillOpacity: 1,
    strokeColor: '#2980b9',
    strokeWidth: 1,
  }), []);

  const edgeStyle = useMemo(() => ({
    strokeColor: '#666',
    strokeWidth: 0.5,
  }), []);

  return (
    <div style={{ flex: 1, position: 'relative' }}>
    <MapContainer
      center={[38.5, -122.1]}
      zoom={13}
      maxZoom={19}
      style={{ width: '100%', height: '100%' }}
      preferCanvas={true}
      ref={mapRef}
    >
      <TileLayer
        attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
        url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
        maxNativeZoom={18}
        maxZoom={19}
      />
      <ScaleControl position="bottomleft" imperial={true} metric={false} />
      <ZoomTracker onZoomChange={handleZoomChange} />

      <FeatureGroup>
        {/* Arcs as colored polylines — clickable to select */}
        {arcs.map((arc, i) => (
          <Polyline
            key={arc.id}
            positions={arc.coordinates.map(([lng, lat]) => [lat, lng] as [number, number])}
            pathOptions={{
              color: arc.id === selectedArcId ? '#ffffff' : ARC_COLORS[i % ARC_COLORS.length],
              weight: arc.id === selectedArcId ? 5 : 3,
              opacity: arc.id === selectedArcId ? 1 : 0.8,
            }}
            eventHandlers={{
              click: (e) => {
                L.DomEvent.stopPropagation(e);
                onSelectArc(arc.id === selectedArcId ? null : arc.id);
              },
            }}
          />
        ))}

        {/* Region outlines as dashed polygons */}
        {regions.map((region) => {
          const regionCoords: [number, number][] = [];
          let prevEnd: [number, number] | null = null;

          for (const arcId of region.arcIds) {
            const arc = arcs.find((a) => a.id === arcId);
            if (!arc || arc.coordinates.length === 0) continue;

            const coords = arc.coordinates.map(([lng, lat]) => [lat, lng] as [number, number]);

            // Reverse this arc's coords if its start doesn't connect to previous end
            if (prevEnd) {
              const start = coords[0];
              const end = coords[coords.length - 1];
              const distToStart = Math.abs(start[0] - prevEnd[0]) + Math.abs(start[1] - prevEnd[1]);
              const distToEnd = Math.abs(end[0] - prevEnd[0]) + Math.abs(end[1] - prevEnd[1]);
              if (distToEnd < distToStart) coords.reverse();
            }

            prevEnd = coords[coords.length - 1];
            regionCoords.push(...coords);
          }

          if (regionCoords.length < 3) return null;
          return (
            <Polyline
              key={region.id}
              positions={[...regionCoords, regionCoords[0]]}
              pathOptions={{ color: '#f39c12', weight: 2, dashArray: '8 4' }}
            />
          );
        })}

        {/* Perimeter fill (behind cells) — built from compact perimeterRing */}
        {meshes.filter((m) => meshVisibility[m.meshId] !== false && m.perimeterRing).map((mesh) => {
          // Convert Float64Array (interleaved [lng,lat,...]) to number[][] for Leaflet GeoJSON
          const perim = mesh.perimeterRing!;
          const ring: number[][] = [];
          for (let i = 0; i < perim.length; i += 2) {
            ring.push([perim[i], perim[i + 1]]);
          }
          // Ensure closed ring
          if (ring.length > 0 && (ring[0][0] !== ring[ring.length - 1][0] || ring[0][1] !== ring[ring.length - 1][1])) {
            ring.push(ring[0]);
          }
          const perimeterGeoJson = {
            type: 'FeatureCollection' as const,
            features: [{
              type: 'Feature' as const,
              geometry: {
                type: 'Polygon' as const,
                coordinates: [ring],
              },
              properties: {},
            }],
          };
          return (
            <GeoJSON
              key={`perimeter-${mesh.meshId}`}
              data={perimeterGeoJson}
              style={() => ({
                fillColor: '#3498db',
                fillOpacity: 0.15,
                color: 'transparent',
                weight: 0,
                smoothFactor: 0,
              })}
            />
          );
        })}

        {/* Mesh cells — canvas tile layer for performance */}
        {meshes.filter((m) => meshVisibility[m.meshId] !== false).map((mesh) => (
          <MeshCellTileLayer
            key={`cells-${mesh.meshId}`}
            cellFlat={mesh.cellFlat}
            style={cellStyle}
          />
        ))}

        {/* Mesh edges — canvas tile layer, only rendered at zoom >= 15 */}
        {zoomLevel >= 15 && meshes.filter((m) => meshVisibility[m.meshId] !== false).map((mesh) => (
          <MeshEdgeTileLayer
            key={`edges-${mesh.meshId}`}
            edgeFlat={mesh.edgeFlat}
            style={edgeStyle}
          />
        ))}

        {/* Mesh vertices — only rendered at zoom >= 17, built from compact vertexPoints */}
        {zoomLevel >= 17 && meshes.filter((m) => meshVisibility[m.meshId] !== false && vertexVisibility[m.meshId] === true).map((mesh) => {
          // Convert Float64Array (interleaved [lng,lat,...]) to GeoJSON point features
          const verts = mesh.vertexPoints;
          const features = [];
          for (let i = 0; i < verts.length; i += 2) {
            features.push({
              type: 'Feature' as const,
              geometry: { type: 'Point' as const, coordinates: [verts[i], verts[i + 1]] },
              properties: { vertexIndex: i / 2 },
            });
          }
          const vertexGeoJson = {
            type: 'FeatureCollection' as const,
            features,
          };
          return (
            <GeoJSON
              key={`verts-${mesh.meshId}`}
              data={vertexGeoJson}
              pointToLayer={(_feature, latlng) =>
                L.circleMarker(latlng, {
                  radius: 2,
                  fillColor: '#e74c3c',
                  fillOpacity: 0.8,
                  color: '#c0392b',
                  weight: 1,
                })
              }
            />
          );
        })}
      </FeatureGroup>
    </MapContainer>
    <button
      onClick={onToggleMeasure}
      title={isMeasuring ? 'Stop Measuring' : 'Measure'}
      style={{
        position: 'absolute',
        top: 10,
        left: 55,
        zIndex: 1000,
        width: 34,
        height: 34,
        background: isMeasuring ? '#e74c3c' : '#fff',
        color: isMeasuring ? '#fff' : '#333',
        border: '2px solid rgba(0,0,0,0.2)',
        borderRadius: 4,
        cursor: 'pointer',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        fontSize: 18,
        lineHeight: 1,
        padding: 0,
        boxShadow: '0 1px 5px rgba(0,0,0,0.15)',
      }}
    >
      <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
        <path d="M21.3 15.3a2.4 2.4 0 0 1 0 3.4l-2.6 2.6a2.4 2.4 0 0 1-3.4 0L2.7 8.7a2.4 2.4 0 0 1 0-3.4l2.6-2.6a2.4 2.4 0 0 1 3.4 0z" />
        <path d="M14.5 12.5l2-2" />
        <path d="M11.5 9.5l2-2" />
        <path d="M8.5 6.5l2-2" />
        <path d="M17.5 15.5l2-2" />
      </svg>
    </button>
    </div>
  );
}
