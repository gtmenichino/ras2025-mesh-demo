import proj4 from 'proj4';

/**
 * Client-side coordinate reprojection using proj4js.
 * Replaces GDAL Projector.TransformPoint() usage on the server.
 */

// Cache registered projections to avoid redundant EPSG lookups
const registeredProjections = new Set<number>();

/**
 * Ensures an EPSG projection is registered with proj4.
 * proj4 includes WGS84 (EPSG:4326) and Web Mercator (EPSG:3857) by default.
 * Other projections are fetched from epsg.io on first use.
 */
async function ensureProjection(epsgCode: number): Promise<void> {
  if (registeredProjections.has(epsgCode)) return;

  // proj4 has these built-in
  if (epsgCode === 4326 || epsgCode === 3857) {
    registeredProjections.add(epsgCode);
    return;
  }

  // Check if already defined
  try {
    proj4(`EPSG:${epsgCode}`);
    registeredProjections.add(epsgCode);
    return;
  } catch {
    // Not registered yet, fetch from epsg.io
  }

  const response = await fetch(`https://epsg.io/${epsgCode}.proj4`);
  if (!response.ok) {
    throw new Error(`Failed to fetch projection definition for EPSG:${epsgCode}`);
  }
  const proj4def = await response.text();
  proj4.defs(`EPSG:${epsgCode}`, proj4def.trim());
  registeredProjections.add(epsgCode);
}

/**
 * Projects coordinates from WGS84 (EPSG:4326) to the specified CRS.
 * Input: [lng, lat] pairs. Output: [x, y] pairs in projected CRS.
 */
export async function projectToEpsg(
  coords: [number, number][],
  epsgCode: number,
): Promise<[number, number][]> {
  await ensureProjection(epsgCode);
  const forward = proj4('EPSG:4326', `EPSG:${epsgCode}`);
  return coords.map((c) => forward.forward(c) as [number, number]);
}

/**
 * Projects coordinates from the specified CRS back to WGS84 (EPSG:4326).
 * Input: [x, y] pairs in projected CRS. Output: [lng, lat] pairs.
 */
export async function projectToWgs84(
  coords: [number, number][],
  epsgCode: number,
): Promise<[number, number][]> {
  await ensureProjection(epsgCode);
  const inverse = proj4(`EPSG:${epsgCode}`, 'EPSG:4326');
  return coords.map((c) => inverse.forward(c) as [number, number]);
}

/**
 * Projects a single point from WGS84 to the specified CRS.
 */
export async function projectPointToEpsg(
  lng: number,
  lat: number,
  epsgCode: number,
): Promise<[number, number]> {
  await ensureProjection(epsgCode);
  return proj4('EPSG:4326', `EPSG:${epsgCode}`).forward([lng, lat]) as [number, number];
}

/**
 * Projects a single point from the specified CRS to WGS84.
 */
export async function projectPointToWgs84(
  x: number,
  y: number,
  epsgCode: number,
): Promise<[number, number]> {
  await ensureProjection(epsgCode);
  return proj4(`EPSG:${epsgCode}`, 'EPSG:4326').forward([x, y]) as [number, number];
}

/**
 * Haversine distance in meters between two WGS84 points.
 */
function haversineMeters(lon0: number, lat0: number, lon1: number, lat1: number): number {
  const R = 6_371_008.8;
  const toRad = Math.PI / 180;
  const dLat = (lat1 - lat0) * toRad;
  const dLon = (lon1 - lon0) * toRad;
  const a =
    Math.sin(dLat / 2) ** 2 +
    Math.cos(lat0 * toRad) * Math.cos(lat1 * toRad) * Math.sin(dLon / 2) ** 2;
  return R * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
}

/**
 * Densifies arc coordinates by interpolating between vertices using Haversine distance.
 * Replaces the server-side densification logic from MeshGeneration.cs lines 843-879.
 *
 * @param coords WGS84 [lng, lat] pairs
 * @param stepMeters Maximum distance between interpolated points (in meters)
 * @returns Densified WGS84 [lng, lat] pairs
 */
export function densifyArc(
  coords: [number, number][],
  stepMeters: number,
): [number, number][] {
  const result: [number, number][] = [];

  for (let i = 0; i < coords.length; i++) {
    if (i < coords.length - 1) {
      const [lon0, lat0] = coords[i];
      const [lon1, lat1] = coords[i + 1];
      const segMeters = haversineMeters(lon0, lat0, lon1, lat1);
      const steps = Math.max(1, Math.ceil(segMeters / stepMeters));

      for (let j = 0; j < steps; j++) {
        const t = j / steps;
        result.push([lon0 + t * (lon1 - lon0), lat0 + t * (lat1 - lat0)]);
      }
    } else {
      // Last point
      result.push(coords[i]);
    }
  }

  return result;
}

/**
 * Computes the densification step size based on the mesh constant size.
 * Mirrors ComputeDensifyStepMeters() from MeshGeneration.cs.
 */
export function computeDensifyStep(constantSize: number, unitSystem: string): number {
  const METERS_PER_FOOT = 0.3048;
  const baseSizeMeters =
    unitSystem === 'US Customary' ? constantSize * METERS_PER_FOOT : constantSize;

  if (!isFinite(baseSizeMeters) || baseSizeMeters <= 0) return 50.0;

  return Math.min(Math.max(baseSizeMeters * 0.5, 5.0), 75.0);
}
