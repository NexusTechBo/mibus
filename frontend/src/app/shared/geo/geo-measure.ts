import { LngLat } from '../map/geojson';

const EARTH_RADIUS_M = 6378137;
const SQUARE_METERS_PER_HECTARE = 10_000;
const SQUARE_METERS_PER_KM2 = 1_000_000;

const hectareFormatter = new Intl.NumberFormat('es-BO', { maximumFractionDigits: 1 });
const squareKmFormatter = new Intl.NumberFormat('es-BO', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

function samePosition(a: LngLat, b: LngLat): boolean {
  return a[0] === b[0] && a[1] === b[1];
}

export function isRingClosed(positions: readonly LngLat[]): boolean {
  return positions.length >= 2 && samePosition(positions[0], positions[positions.length - 1]);
}

export function closeRing(positions: readonly LngLat[]): LngLat[] {
  return positions.length === 0 || isRingClosed(positions)
    ? [...positions]
    : [...positions, positions[0]];
}

export function openRing(positions: readonly LngLat[]): LngLat[] {
  return isRingClosed(positions) ? positions.slice(0, -1) : [...positions];
}

export function vertexCount(positions: readonly LngLat[]): number {
  return openRing(positions).length;
}

function radians(degrees: number): number {
  return (degrees * Math.PI) / 180;
}

export function ringAreaM2(positions: readonly LngLat[]): number {
  const vertices = openRing(positions);
  const count = vertices.length;
  if (count < 3) {
    return 0;
  }
  let total = 0;
  for (let index = 0; index < count; index++) {
    const previous = vertices[(index + count - 1) % count];
    const current = vertices[index];
    const next = vertices[(index + 1) % count];
    total += (radians(next[0]) - radians(previous[0])) * Math.sin(radians(current[1]));
  }
  return Math.abs((total * EARTH_RADIUS_M * EARTH_RADIUS_M) / 2);
}

export function formatArea(squareMeters: number | null | undefined): string {
  if (squareMeters === null || squareMeters === undefined || !Number.isFinite(squareMeters)) {
    return '—';
  }
  return squareMeters < SQUARE_METERS_PER_KM2
    ? `${hectareFormatter.format(squareMeters / SQUARE_METERS_PER_HECTARE)} ha`
    : `${squareKmFormatter.format(squareMeters / SQUARE_METERS_PER_KM2)} km²`;
}
