import { Observable } from 'rxjs';
import { closeRing } from '../geo/geo-measure';
import { LineShape, LngLat, PointShape, PolygonShape } from './geojson';

export type DrawMode = 'line' | 'polygon' | 'point' | 'select' | 'static';

export type DrawGeometry = PolygonShape | LineShape | PointShape;

export interface DrawOptions {
  snapTargets?: readonly DrawGeometry[];
}

export interface DrawController {
  readonly changes: Observable<DrawGeometry[]>;
  setMode(mode: DrawMode): void;
  load(geometries: readonly DrawGeometry[]): boolean;
  snapshot(): DrawGeometry[];
  highlight(position: LngLat | null): void;
  destroy(): void;
}

export interface DrawSnapshotFeature {
  id?: string | number;
  type?: 'Feature';
  geometry: { type: string; coordinates: unknown };
  properties: Record<string, unknown>;
}

export interface DrawStoreFeature {
  type: 'Feature';
  geometry: DrawGeometry;
  properties: { mode: string };
}

export const DRAW_COORDINATE_PRECISION = 7;
export const SNAP_TARGET_MODE = 'snap-target';
export const HIGHLIGHT_MODE = 'highlight';

export const DRAW_MODE_NAMES: Record<DrawMode, string> = {
  line: 'linestring',
  polygon: 'polygon',
  point: 'point',
  select: 'select',
  static: 'static',
};

const GEOMETRY_MODE_NAMES: Record<DrawGeometry['type'], string> = {
  Polygon: DRAW_MODE_NAMES.polygon,
  LineString: DRAW_MODE_NAMES.line,
  Point: DRAW_MODE_NAMES.point,
};

const EDITABLE_GEOMETRY_TYPES: Record<string, DrawGeometry['type']> = {
  [DRAW_MODE_NAMES.polygon]: 'Polygon',
  [DRAW_MODE_NAMES.line]: 'LineString',
  [DRAW_MODE_NAMES.point]: 'Point',
};

const PRECISION_FACTOR = 10 ** DRAW_COORDINATE_PRECISION;

function round(value: number): number {
  return Math.round(value * PRECISION_FACTOR) / PRECISION_FACTOR;
}

export function toLngLat(position: unknown): LngLat | null {
  if (!Array.isArray(position) || position.length < 2) {
    return null;
  }
  const [lng, lat] = position;
  return typeof lng === 'number' &&
    typeof lat === 'number' &&
    Number.isFinite(lng) &&
    Number.isFinite(lat)
    ? [round(lng), round(lat)]
    : null;
}

function toPositions(value: unknown): LngLat[] | null {
  if (!Array.isArray(value)) {
    return null;
  }
  const positions: LngLat[] = [];
  for (const item of value) {
    const position = toLngLat(item);
    if (!position) {
      return null;
    }
    positions.push(position);
  }
  return positions;
}

function toDrawGeometry(geometry: DrawSnapshotFeature['geometry']): DrawGeometry | null {
  switch (geometry.type) {
    case 'Point': {
      const position = toLngLat(geometry.coordinates);
      return position ? { type: 'Point', coordinates: position } : null;
    }
    case 'LineString': {
      const positions = toPositions(geometry.coordinates);
      return positions && positions.length >= 2
        ? { type: 'LineString', coordinates: positions }
        : null;
    }
    case 'Polygon': {
      if (!Array.isArray(geometry.coordinates)) {
        return null;
      }
      const rings = geometry.coordinates.map(toPositions);
      return rings.length > 0 &&
        rings.every((positions) => positions !== null && positions.length >= 4)
        ? { type: 'Polygon', coordinates: rings as LngLat[][] }
        : null;
    }
    default:
      return null;
  }
}

export function geometriesFromSnapshot(features: readonly DrawSnapshotFeature[]): DrawGeometry[] {
  const geometries: DrawGeometry[] = [];
  for (const feature of features) {
    const mode = feature.properties['mode'];
    const expectedType = typeof mode === 'string' ? EDITABLE_GEOMETRY_TYPES[mode] : undefined;
    if (
      expectedType === undefined ||
      feature.geometry.type !== expectedType ||
      feature.properties['currentlyDrawing'] === true
    ) {
      continue;
    }
    const geometry = toDrawGeometry(feature.geometry);
    if (geometry) {
      geometries.push(geometry);
    }
  }
  return geometries;
}

function storeGeometry(geometry: DrawGeometry): DrawGeometry {
  switch (geometry.type) {
    case 'Point':
      return {
        type: 'Point',
        coordinates: [round(geometry.coordinates[0]), round(geometry.coordinates[1])],
      };
    case 'LineString':
      return {
        type: 'LineString',
        coordinates: geometry.coordinates.map(([lng, lat]) => [round(lng), round(lat)]),
      };
    case 'Polygon':
      return {
        type: 'Polygon',
        coordinates: [
          closeRing((geometry.coordinates[0] ?? []).map(([lng, lat]) => [round(lng), round(lat)])),
        ],
      };
  }
}

export function storeFeatures(
  geometries: readonly DrawGeometry[],
  mode?: string,
): DrawStoreFeature[] {
  return geometries.map((geometry) => ({
    type: 'Feature',
    geometry: storeGeometry(geometry),
    properties: { mode: mode ?? GEOMETRY_MODE_NAMES[geometry.type] },
  }));
}
