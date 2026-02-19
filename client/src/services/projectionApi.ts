import type { ProjectionInfo } from '../types';

export async function searchProjectionsByName(query: string, limit = 50): Promise<ProjectionInfo[]> {
  const params = new URLSearchParams({ q: query, limit: String(limit) });
  const response = await fetch(`/api/projections/search?${params}`);
  if (!response.ok) throw new Error('Failed to search projections');
  return response.json();
}

export async function searchProjectionsByLocation(lat: number, lng: number, limit = 50): Promise<ProjectionInfo[]> {
  const params = new URLSearchParams({ lat: String(lat), lng: String(lng), limit: String(limit) });
  const response = await fetch(`/api/projections/by-location?${params}`);
  if (!response.ok) throw new Error('Failed to search projections by location');
  return response.json();
}

export async function getProjectionByCode(code: number, authName = 'EPSG'): Promise<ProjectionInfo | null> {
  const params = new URLSearchParams({ authName, code: String(code) });
  const response = await fetch(`/api/projections/by-code?${params}`);
  if (response.status === 404) return null;
  if (!response.ok) throw new Error('Failed to look up projection');
  return response.json();
}
