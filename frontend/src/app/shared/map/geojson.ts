export type LngLat = [number, number];

export interface PointShape {
  type: 'Point';
  coordinates: LngLat;
}

export interface LineShape {
  type: 'LineString';
  coordinates: LngLat[];
}

export interface PolygonShape {
  type: 'Polygon';
  coordinates: LngLat[][];
}

export type Shape = PointShape | LineShape | PolygonShape;

export interface Feature<S extends Shape = Shape, P = unknown> {
  type: 'Feature';
  geometry: S;
  properties: P;
}

export interface FeatureCollection<S extends Shape = Shape, P = unknown> {
  type: 'FeatureCollection';
  features: Feature<S, P>[];
}

export type Bounds = [LngLat, LngLat];

export function featureCollection<S extends Shape, P>(
  features: Feature<S, P>[],
): FeatureCollection<S, P> {
  return { type: 'FeatureCollection', features };
}

export const EMPTY_COLLECTION: FeatureCollection = featureCollection([]);

export function boundsOf(lines: readonly (readonly LngLat[])[]): Bounds | null {
  let minLng = Infinity;
  let minLat = Infinity;
  let maxLng = -Infinity;
  let maxLat = -Infinity;
  for (const line of lines) {
    for (const [lng, lat] of line) {
      minLng = Math.min(minLng, lng);
      minLat = Math.min(minLat, lat);
      maxLng = Math.max(maxLng, lng);
      maxLat = Math.max(maxLat, lat);
    }
  }
  return Number.isFinite(minLng)
    ? [
        [minLng, minLat],
        [maxLng, maxLat],
      ]
    : null;
}
