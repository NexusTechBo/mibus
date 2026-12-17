import { CreateRouteRequest } from '../../../api/models/create-route-request';
import { Direction } from '../../../api/models/direction';
import { RouteResponse } from '../../../api/models/route-response';
import { UpdateRouteRequest } from '../../../api/models/update-route-request';
import {
  insertByProgress,
  lineLengthM,
  longestJump,
  projectOnLine,
  reverseLine,
} from '../../../shared/geo/geo-measure';
import { LngLat } from '../../../shared/map/geojson';

export interface RouteLandmarkDraft {
  name: string;
  point: LngLat;
}

export interface RouteEditModel {
  geometry: string;
  landmarks: string;
}

export interface RouteVertexError {
  index: number;
  position: LngLat | null;
  message: string;
}

export interface RouteServerErrors {
  vertices: RouteVertexError[];
  geometry: string[];
  landmarks: string[];
  rows: Record<number, string[]>;
  general: string[];
}

export interface RouteCheck {
  geometryErrors: string[];
  geometryWarnings: string[];
  jumpIndex: number | null;
  landmarkErrors: string[];
  rowErrors: Record<number, string>;
  rowWarnings: Record<number, string>;
}

export const MIN_ROUTE_VERTICES = 2;
export const MAX_ROUTE_VERTICES = 5000;
export const MANY_ROUTE_VERTICES = 2000;
export const MIN_ROUTE_LENGTH_M = 500;
export const MAX_ROUTE_LENGTH_M = 100_000;
export const MAX_ROUTE_JUMP_M = 1000;
export const MAX_LANDMARK_DISTANCE_M = 150;
export const MAX_LANDMARKS = 50;
export const LANDMARK_NAME_MAX_LENGTH = 120;

export const MISSING_LINE_MESSAGE = 'Dibuje el recorrido en el mapa o impórtelo.';

const VERTEX_ERROR_KEY = /^geometry\.coordinates\[(\d+)\]$/i;
const GEOMETRY_ERROR_KEY = /^geometry(\.|\[|$)/i;
const ROW_ERROR_KEY = /^landmarks\[(\d+)\](\.|$)/i;
const LANDMARKS_ERROR_KEY = /^landmarks$/i;

export const EMPTY_ROUTE_MODEL: RouteEditModel = { geometry: '', landmarks: '' };

export function serializeLine(positions: readonly LngLat[] | null | undefined): string {
  return positions && positions.length > 0 ? JSON.stringify(positions) : '';
}

export function parseLine(value: string): LngLat[] | null {
  if (value === '') {
    return null;
  }
  const parsed: unknown = JSON.parse(value);
  return Array.isArray(parsed) ? (parsed as LngLat[]) : null;
}

export function serializeLandmarks(landmarks: readonly RouteLandmarkDraft[]): string {
  return landmarks.length > 0
    ? JSON.stringify(landmarks.map(({ name, point }) => ({ name, point })))
    : '';
}

export function parseLandmarks(value: string): RouteLandmarkDraft[] {
  if (value === '') {
    return [];
  }
  const parsed: unknown = JSON.parse(value);
  return Array.isArray(parsed) ? (parsed as RouteLandmarkDraft[]) : [];
}

export function routeLine(route: Pick<RouteResponse, 'geometry'>): LngLat[] {
  return route.geometry.coordinates.map(([lng, lat]) => [lng, lat] as LngLat);
}

export function routeLandmarks(route: Pick<RouteResponse, 'landmarks'>): RouteLandmarkDraft[] {
  return route.landmarks.map((landmark) => ({
    name: landmark.name,
    point: [landmark.point.coordinates[0], landmark.point.coordinates[1]],
  }));
}

export function routeEditModel(route: RouteResponse | null): RouteEditModel {
  return route
    ? {
        geometry: serializeLine(routeLine(route)),
        landmarks: serializeLandmarks(routeLandmarks(route)),
      }
    : EMPTY_ROUTE_MODEL;
}

export function sameRouteModel(a: RouteEditModel, b: RouteEditModel): boolean {
  return a.geometry === b.geometry && a.landmarks === b.landmarks;
}

export function reversedRoute(
  line: readonly LngLat[],
  landmarks: readonly RouteLandmarkDraft[],
): { line: LngLat[]; landmarks: RouteLandmarkDraft[] } {
  return { line: reverseLine(line), landmarks: [...landmarks].reverse() };
}

function landmarkInputs(model: RouteEditModel) {
  return parseLandmarks(model.landmarks).map((landmark) => ({
    name: landmark.name.trim(),
    point: { type: 'Point' as const, coordinates: [landmark.point[0], landmark.point[1]] },
  }));
}

function lineInput(model: RouteEditModel) {
  return { type: 'LineString' as const, coordinates: parseLine(model.geometry) ?? [] };
}

export function toCreateRequest(
  model: RouteEditModel,
  lineId: string,
  direction: Direction,
): CreateRouteRequest {
  return { lineId, direction, geometry: lineInput(model), landmarks: landmarkInputs(model) };
}

export function toUpdateRequest(model: RouteEditModel, rowVersion: number): UpdateRouteRequest {
  return { geometry: lineInput(model), landmarks: landmarkInputs(model), rowVersion };
}

export function addLandmark(
  landmarks: readonly RouteLandmarkDraft[],
  landmark: RouteLandmarkDraft,
  line: readonly LngLat[] | null,
): { landmarks: RouteLandmarkDraft[]; index: number } {
  const result = insertByProgress(landmarks, landmark, line ?? [], (item) => item.point);
  return { landmarks: result, index: result.indexOf(landmark) };
}

export function renameLandmark(
  landmarks: readonly RouteLandmarkDraft[],
  index: number,
  name: string,
): RouteLandmarkDraft[] {
  return landmarks.map((landmark, current) =>
    current === index ? { ...landmark, name } : landmark,
  );
}

export function relocateLandmark(
  landmarks: readonly RouteLandmarkDraft[],
  index: number,
  point: LngLat,
): RouteLandmarkDraft[] {
  return landmarks.map((landmark, current) =>
    current === index ? { ...landmark, point } : landmark,
  );
}

export function removeLandmark(
  landmarks: readonly RouteLandmarkDraft[],
  index: number,
): RouteLandmarkDraft[] {
  return landmarks.filter((_, current) => current !== index);
}

export function moveLandmark(
  landmarks: readonly RouteLandmarkDraft[],
  index: number,
  offset: -1 | 1,
): RouteLandmarkDraft[] {
  const target = index + offset;
  if (target < 0 || target >= landmarks.length) {
    return [...landmarks];
  }
  const result = [...landmarks];
  [result[index], result[target]] = [result[target], result[index]];
  return result;
}

function meters(value: number): string {
  return String(Math.round(value));
}

export function checkRoute(
  line: readonly LngLat[] | null,
  landmarks: readonly RouteLandmarkDraft[],
): RouteCheck {
  const check: RouteCheck = {
    geometryErrors: [],
    geometryWarnings: [],
    jumpIndex: null,
    landmarkErrors: [],
    rowErrors: {},
    rowWarnings: {},
  };
  if (!line || line.length === 0) {
    check.geometryErrors.push(MISSING_LINE_MESSAGE);
  } else if (line.length < MIN_ROUTE_VERTICES) {
    check.geometryErrors.push('El recorrido necesita al menos 2 puntos distintos.');
  } else if (line.length > MAX_ROUTE_VERTICES) {
    check.geometryErrors.push(
      `El recorrido tiene ${line.length} puntos; puede tener como máximo ${MAX_ROUTE_VERTICES}.`,
    );
  } else {
    const length = lineLengthM(line);
    if (length < MIN_ROUTE_LENGTH_M) {
      check.geometryWarnings.push(
        `El recorrido mide unos ${meters(length)} m; debe medir al menos ${MIN_ROUTE_LENGTH_M} m.`,
      );
    } else if (length > MAX_ROUTE_LENGTH_M) {
      check.geometryWarnings.push(
        `El recorrido mide unos ${Math.round(length / 1000)} km; no puede medir más de ${MAX_ROUTE_LENGTH_M / 1000} km.`,
      );
    }
    const jump = longestJump(line);
    if (jump && jump.lengthM > MAX_ROUTE_JUMP_M) {
      check.jumpIndex = jump.toIndex;
      check.geometryWarnings.push(
        `Hay un salto de unos ${meters(jump.lengthM)} m entre los puntos ${jump.fromIndex + 1} y ${jump.toIndex + 1} (marcado en el mapa); el máximo es ${MAX_ROUTE_JUMP_M} m. Agregue puntos intermedios siguiendo las calles.`,
      );
    }
    if (line.length >= MANY_ROUTE_VERTICES) {
      check.geometryWarnings.push(
        `El recorrido tiene ${line.length} puntos: el mapa puede ir lento al editarlo.`,
      );
    }
  }
  if (landmarks.length > MAX_LANDMARKS) {
    check.landmarkErrors.push(
      `Puede haber como máximo ${MAX_LANDMARKS} puntos de referencia; hay ${landmarks.length}.`,
    );
  }
  const usableLine = line && line.length >= MIN_ROUTE_VERTICES ? line : null;
  landmarks.forEach((landmark, index) => {
    const name = landmark.name.trim();
    if (name === '') {
      check.rowErrors[index] = 'Ingrese el nombre del punto de referencia.';
    } else if (name.length > LANDMARK_NAME_MAX_LENGTH) {
      check.rowErrors[index] =
        `El nombre no puede tener más de ${LANDMARK_NAME_MAX_LENGTH} caracteres.`;
    }
    const projection = usableLine ? projectOnLine(landmark.point, usableLine) : null;
    if (projection && projection.distanceM > MAX_LANDMARK_DISTANCE_M) {
      check.rowWarnings[index] =
        `Está a unos ${meters(projection.distanceM)} m del recorrido; debe estar a ${MAX_LANDMARK_DISTANCE_M} m o menos.`;
    }
  });
  return check;
}

export function hasBlockingIssues(check: RouteCheck): boolean {
  return (
    check.geometryErrors.length > 0 ||
    check.landmarkErrors.length > 0 ||
    Object.keys(check.rowErrors).length > 0
  );
}

export function routeServerErrors(
  errors: Record<string, string[]>,
  sentLine: readonly LngLat[],
): RouteServerErrors {
  const result: RouteServerErrors = {
    vertices: [],
    geometry: [],
    landmarks: [],
    rows: {},
    general: [],
  };
  for (const [key, messages] of Object.entries(errors)) {
    const vertex = VERTEX_ERROR_KEY.exec(key);
    const row = ROW_ERROR_KEY.exec(key);
    if (vertex) {
      const index = Number(vertex[1]);
      for (const message of messages) {
        result.vertices.push({ index, position: sentLine[index] ?? null, message });
      }
    } else if (GEOMETRY_ERROR_KEY.test(key)) {
      result.geometry.push(...messages);
    } else if (row) {
      const index = Number(row[1]);
      result.rows[index] = [...(result.rows[index] ?? []), ...messages];
    } else if (LANDMARKS_ERROR_KEY.test(key)) {
      result.landmarks.push(...messages);
    } else {
      result.general.push(...messages);
    }
  }
  result.vertices.sort((a, b) => a.index - b.index);
  return result;
}
