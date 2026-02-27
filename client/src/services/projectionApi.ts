import type { ProjectionInfo } from '../types';

const isStaticSite = import.meta.env.VITE_STATIC_SITE === 'true';

// --- Compact JSON record from projections.json ---
interface CompactProj {
  a: string;  // authName
  c: number;  // code
  n: string;  // name
  s: number;  // southLat
  nr: number; // northLat
  w: number;  // westLon
  e: number;  // eastLon
  an: string; // areaName
}

function expand(r: CompactProj): ProjectionInfo {
  return {
    authName: r.a,
    code: r.c,
    name: r.n,
    southLat: r.s,
    northLat: r.nr,
    westLon: r.w,
    eastLon: r.e,
    areaName: r.an,
  };
}

// --- Client-side projection index (lazy-loaded) ---
let indexPromise: Promise<CompactProj[]> | null = null;

function loadIndex(): Promise<CompactProj[]> {
  if (!indexPromise) {
    indexPromise = fetch(`${import.meta.env.BASE_URL}projections.json`)
      .then((res) => {
        if (!res.ok) throw new Error('Failed to load projection index');
        return res.json() as Promise<CompactProj[]>;
      });
  }
  return indexPromise;
}

// --- Client-side search implementations ---

async function clientSearchByName(query: string, limit = 50): Promise<ProjectionInfo[]> {
  const index = await loadIndex();
  const q = query.toLowerCase();
  const matches: ProjectionInfo[] = [];
  for (const r of index) {
    if (r.n.toLowerCase().includes(q)) {
      matches.push(expand(r));
      if (matches.length >= limit) break;
    }
  }
  return matches;
}

async function clientSearchByLocation(lat: number, lng: number, limit = 50): Promise<ProjectionInfo[]> {
  const index = await loadIndex();
  const matches: { proj: ProjectionInfo; area: number }[] = [];
  for (const r of index) {
    if (lat >= r.s && lat <= r.nr && lng >= r.w && lng <= r.e) {
      const area = (r.nr - r.s) * (r.e - r.w);
      matches.push({ proj: expand(r), area });
    }
  }
  // Sort by area ascending (smallest/most specific first)
  matches.sort((a, b) => a.area - b.area);
  return matches.slice(0, limit).map((m) => m.proj);
}

async function clientGetByCode(code: number, authName = 'EPSG'): Promise<ProjectionInfo | null> {
  const index = await loadIndex();
  const r = index.find((p) => p.a === authName && p.c === code);
  return r ? expand(r) : null;
}

// --- Server-side API implementations ---

async function serverSearchByName(query: string, limit = 50): Promise<ProjectionInfo[]> {
  const params = new URLSearchParams({ q: query, limit: String(limit) });
  const response = await fetch(`/api/projections/search?${params}`);
  if (!response.ok) throw new Error('Failed to search projections');
  return response.json();
}

async function serverSearchByLocation(lat: number, lng: number, limit = 50): Promise<ProjectionInfo[]> {
  const params = new URLSearchParams({ lat: String(lat), lng: String(lng), limit: String(limit) });
  const response = await fetch(`/api/projections/by-location?${params}`);
  if (!response.ok) throw new Error('Failed to search projections by location');
  return response.json();
}

async function serverGetByCode(code: number, authName = 'EPSG'): Promise<ProjectionInfo | null> {
  const params = new URLSearchParams({ authName, code: String(code) });
  const response = await fetch(`/api/projections/by-code?${params}`);
  if (response.status === 404) return null;
  if (!response.ok) throw new Error('Failed to look up projection');
  return response.json();
}

// --- Exported API (routes to client or server based on environment) ---

export const searchProjectionsByName = isStaticSite ? clientSearchByName : serverSearchByName;
export const searchProjectionsByLocation = isStaticSite ? clientSearchByLocation : serverSearchByLocation;
export const getProjectionByCode = isStaticSite ? clientGetByCode : serverGetByCode;
