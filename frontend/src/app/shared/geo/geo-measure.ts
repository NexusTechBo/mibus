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

const MEAN_EARTH_RADIUS_M = 6371008.8;
const METERS_PER_DEGREE = (Math.PI * MEAN_EARTH_RADIUS_M) / 180;
export const PROJECTION_TIE_M = 1;

export interface LineJump {
  fromIndex: number;
  toIndex: number;
  lengthM: number;
}

export interface LineProjection {
  progressM: number;
  distanceM: number;
}

export function distanceM(a: LngLat, b: LngLat): number {
  const deltaLat = radians(b[1] - a[1]);
  const deltaLng = radians(b[0] - a[0]);
  const h =
    Math.sin(deltaLat / 2) ** 2 +
    Math.cos(radians(a[1])) * Math.cos(radians(b[1])) * Math.sin(deltaLng / 2) ** 2;
  return 2 * MEAN_EARTH_RADIUS_M * Math.asin(Math.min(1, Math.sqrt(h)));
}

export function cumulativeDistances(positions: readonly LngLat[]): number[] {
  const distances: number[] = [];
  let total = 0;
  positions.forEach((position, index) => {
    if (index > 0) {
      total += distanceM(positions[index - 1], position);
    }
    distances.push(total);
  });
  return distances;
}

export function lineLengthM(positions: readonly LngLat[]): number {
  return cumulativeDistances(positions).at(-1) ?? 0;
}

export function longestJump(positions: readonly LngLat[]): LineJump | null {
  let longest: LineJump | null = null;
  for (let index = 1; index < positions.length; index++) {
    const lengthM = distanceM(positions[index - 1], positions[index]);
    if (!longest || lengthM > longest.lengthM) {
      longest = { fromIndex: index - 1, toIndex: index, lengthM };
    }
  }
  return longest;
}

export function reverseLine(positions: readonly LngLat[]): LngLat[] {
  return [...positions].reverse();
}

type LocalPoint = [number, number];

function localProjector(latitude: number): (position: LngLat) => LocalPoint {
  const lngScale = METERS_PER_DEGREE * Math.cos(radians(latitude));
  return ([lng, lat]) => [lng * lngScale, lat * METERS_PER_DEGREE];
}

function closestOnSegment(point: LocalPoint, start: LocalPoint, end: LocalPoint): number {
  const dx = end[0] - start[0];
  const dy = end[1] - start[1];
  const lengthSquared = dx * dx + dy * dy;
  if (lengthSquared === 0) {
    return 0;
  }
  const t = ((point[0] - start[0]) * dx + (point[1] - start[1]) * dy) / lengthSquared;
  return Math.min(1, Math.max(0, t));
}

function planarDistance(a: LocalPoint, b: LocalPoint): number {
  return Math.hypot(a[0] - b[0], a[1] - b[1]);
}

function lerp(a: LocalPoint | LngLat, b: LocalPoint | LngLat, t: number): [number, number] {
  return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];
}

function meanLatitude(positions: readonly LngLat[]): number {
  return positions.reduce((total, [, lat]) => total + lat, 0) / Math.max(1, positions.length);
}

export function simplifyLine(positions: readonly LngLat[], toleranceM: number): LngLat[] {
  if (positions.length < 3 || !(toleranceM > 0)) {
    return [...positions];
  }
  const project = localProjector(meanLatitude(positions));
  const local = positions.map(project);
  const keep = new Array<boolean>(positions.length).fill(false);
  keep[0] = true;
  keep[positions.length - 1] = true;
  const stack: [number, number][] = [[0, positions.length - 1]];
  while (stack.length > 0) {
    const [first, last] = stack.pop()!;
    let farthestIndex = -1;
    let farthestDistance = toleranceM;
    for (let index = first + 1; index < last; index++) {
      const t = closestOnSegment(local[index], local[first], local[last]);
      const distance = planarDistance(local[index], lerp(local[first], local[last], t));
      if (distance > farthestDistance) {
        farthestIndex = index;
        farthestDistance = distance;
      }
    }
    if (farthestIndex >= 0) {
      keep[farthestIndex] = true;
      stack.push([first, farthestIndex], [farthestIndex, last]);
    }
  }
  return positions.filter((_, index) => keep[index]);
}

function pointAlong(
  positions: readonly LngLat[],
  distances: readonly number[],
  targetM: number,
): { index: number; position: LngLat } {
  const index = Math.max(
    1,
    distances.findIndex((distance) => distance >= targetM),
  );
  const segmentM = distances[index] - distances[index - 1];
  const t = segmentM === 0 ? 0 : (targetM - distances[index - 1]) / segmentM;
  return { index, position: lerp(positions[index - 1], positions[index], t) };
}

export function trimLine(positions: readonly LngLat[], fromM: number, toM: number): LngLat[] {
  if (positions.length < 2) {
    return [...positions];
  }
  const distances = cumulativeDistances(positions);
  const total = distances[distances.length - 1];
  const start = Math.min(Math.max(0, fromM), total);
  const end = Math.min(Math.max(0, toM), total);
  if (end <= start) {
    return [];
  }
  const head = pointAlong(positions, distances, start);
  const tail = pointAlong(positions, distances, end);
  const trimmed: LngLat[] = [head.position];
  for (let index = head.index; index < tail.index; index++) {
    if (distances[index] > start) {
      trimmed.push(positions[index]);
    }
  }
  trimmed.push(tail.position);
  return trimmed.filter(
    (position, index) =>
      index === 0 ||
      !(position[0] === trimmed[index - 1][0] && position[1] === trimmed[index - 1][1]),
  );
}

function projectBetween(
  point: LngLat,
  line: readonly LngLat[],
  distances: readonly number[],
  fromM: number,
  toM: number,
): LineProjection[] {
  const project = localProjector(point[1]);
  const target = project(point);
  const candidates: LineProjection[] = [];
  for (let index = 1; index < line.length; index++) {
    const startM = distances[index - 1];
    const endM = distances[index];
    if (endM < fromM || startM > toM) {
      continue;
    }
    const start = project(line[index - 1]);
    const end = project(line[index]);
    const segmentM = endM - startM;
    const minT = segmentM === 0 ? 0 : Math.max(0, (fromM - startM) / segmentM);
    const maxT = segmentM === 0 ? 1 : Math.min(1, (toM - startM) / segmentM);
    const t = Math.min(maxT, Math.max(minT, closestOnSegment(target, start, end)));
    candidates.push({
      progressM: startM + segmentM * t,
      distanceM: planarDistance(target, lerp(start, end, t)),
    });
  }
  return candidates;
}

function nearest(candidates: readonly LineProjection[]): LineProjection | null {
  if (candidates.length === 0) {
    return null;
  }
  const best = Math.min(...candidates.map((candidate) => candidate.distanceM));
  return candidates.find((candidate) => candidate.distanceM <= best + PROJECTION_TIE_M) ?? null;
}

export function projectOnLine(
  point: LngLat,
  line: readonly LngLat[],
  fromProgressM = 0,
): LineProjection | null {
  if (line.length === 0) {
    return null;
  }
  if (line.length === 1) {
    return { progressM: 0, distanceM: distanceM(point, line[0]) };
  }
  const distances = cumulativeDistances(line);
  const total = distances[distances.length - 1];
  const fromM = Math.min(Math.max(0, fromProgressM), total);
  return nearest(projectBetween(point, line, distances, fromM, total));
}

export function routeProgresses(
  points: readonly LngLat[],
  line: readonly LngLat[],
): (number | null)[] {
  let previous = 0;
  return points.map((point) => {
    const projection = projectOnLine(point, line, previous);
    if (projection) {
      previous = projection.progressM;
    }
    return projection?.progressM ?? null;
  });
}

export function insertByProgress<T>(
  items: readonly T[],
  item: T,
  line: readonly LngLat[],
  positionOf: (value: T) => LngLat,
): T[] {
  if (line.length < 2) {
    return [...items, item];
  }
  const distances = cumulativeDistances(line);
  const total = distances[distances.length - 1];
  const progresses = routeProgresses(items.map(positionOf), line).map((value) => value ?? 0);
  const gaps = progresses.length + 1;
  const options: { index: number; distanceM: number }[] = [];
  for (let index = 0; index < gaps; index++) {
    const fromM = index === 0 ? 0 : progresses[index - 1];
    const toM = index === progresses.length ? total : Math.max(fromM, progresses[index]);
    const projection = nearest(projectBetween(positionOf(item), line, distances, fromM, toM));
    if (projection) {
      options.push({ index, distanceM: projection.distanceM });
    }
  }
  if (options.length === 0) {
    return [...items, item];
  }
  const best = Math.min(...options.map((option) => option.distanceM));
  const index = [...options]
    .reverse()
    .find((option) => option.distanceM <= best + PROJECTION_TIE_M)!.index;
  return [...items.slice(0, index), item, ...items.slice(index)];
}
