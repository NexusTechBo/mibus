import { Direction } from '../../../api/models/direction';
import { ZoneResponse } from '../../../api/models/zone-response';
import {
  boundsOf,
  EMPTY_COLLECTION,
  FeatureCollection,
  featureCollection,
  LineShape,
  LngLat,
  PointShape,
  PolygonShape,
} from '../../../shared/map/geojson';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { MAP_LABEL_FONT } from '../../../shared/map/map-style';
import { zonePolygon, zoneRing } from '../zones/zone-map';
import { RouteLandmarkDraft } from './route-edit-model';

const ROUTE_COLOR = '#0E6B55';
const ROUTE_INBOUND_COLOR = '#0A4F3F';
const ZONE_COLOR = '#0E6B55';
const OPPOSITE_COLOR = '#8A9590';
const REFERENCE_COLOR = '#5A6662';
const LANDMARK_COLOR = '#0F1A17';
const FLAGGED_COLOR = '#D9443A';
const PREVIEW_COLOR = '#2563EB';
const PREVIEW_CUT_COLOR = '#8A9590';
const FIT_PADDING = 48;

export interface RouteLineProperties {
  direction: Direction;
}

export interface LandmarkProperties {
  label: string;
  flagged: boolean;
}

export interface PreviewProperties {
  kept: boolean;
}

export interface DirectedLine {
  direction: Direction;
  coordinates: LngLat[];
}

function lineCollection<P>(
  lines: readonly { coordinates: readonly LngLat[]; properties: P }[],
): FeatureCollection<LineShape, P> {
  return featureCollection(
    lines
      .filter((line) => line.coordinates.length >= 2)
      .map((line) => ({
        type: 'Feature',
        geometry: { type: 'LineString', coordinates: [...line.coordinates] },
        properties: line.properties,
      })),
  );
}

export function singleLineCollection(
  positions: readonly LngLat[] | null,
): FeatureCollection<LineShape, Record<string, never>> {
  return lineCollection(positions ? [{ coordinates: positions, properties: {} }] : []);
}

export function directedLinesCollection(
  lines: readonly DirectedLine[],
): FeatureCollection<LineShape, RouteLineProperties> {
  return lineCollection(
    lines.map((line) => ({
      coordinates: line.coordinates,
      properties: { direction: line.direction },
    })),
  );
}

export function routeZonesCollection(
  zones: readonly ZoneResponse[],
): FeatureCollection<PolygonShape, { name: string }> {
  return featureCollection(
    zones
      .filter((zone) => zoneRing(zone).length >= 4)
      .map((zone) => ({
        type: 'Feature',
        geometry: zonePolygon(zone),
        properties: { name: zone.name },
      })),
  );
}

export function landmarkCollection(
  landmarks: readonly RouteLandmarkDraft[],
  flagged: ReadonlySet<number> = new Set(),
): FeatureCollection<PointShape, LandmarkProperties> {
  return featureCollection(
    landmarks.map((landmark, index) => ({
      type: 'Feature',
      geometry: { type: 'Point', coordinates: landmark.point },
      properties: {
        label: `${index + 1}. ${landmark.name.trim() || 'Sin nombre'}`,
        flagged: flagged.has(index),
      },
    })),
  );
}

export function previewCollection(
  full: readonly LngLat[],
  kept: readonly LngLat[],
): FeatureCollection<LineShape, PreviewProperties> {
  return lineCollection([
    { coordinates: full, properties: { kept: false } },
    { coordinates: kept, properties: { kept: true } },
  ]);
}

export function addPreviewLayers(adapter: MapAdapter): void {
  adapter.setSource('import-preview', EMPTY_COLLECTION);
  adapter.addLayer({
    id: 'import-preview-cut',
    type: 'line',
    source: 'import-preview',
    filter: ['==', ['get', 'kept'], false],
    layout: { 'line-cap': 'round', 'line-join': 'round' },
    paint: { 'line-color': PREVIEW_CUT_COLOR, 'line-width': 3, 'line-dasharray': [1, 1.5] },
  });
  adapter.addLayer({
    id: 'import-preview-kept',
    type: 'line',
    source: 'import-preview',
    filter: ['==', ['get', 'kept'], true],
    layout: { 'line-cap': 'round', 'line-join': 'round' },
    paint: { 'line-color': PREVIEW_COLOR, 'line-width': 4, 'line-opacity': 0.9 },
  });
}

export function fitLines(adapter: MapAdapter, lines: readonly (readonly LngLat[])[]): boolean {
  const bounds = boundsOf(lines);
  if (!bounds) {
    return false;
  }
  adapter.fitBounds(bounds, FIT_PADDING);
  return true;
}

export class RouteMap {
  constructor(private readonly adapter: MapAdapter) {
    for (const source of [
      'route-zones',
      'route-reference',
      'route-opposite',
      'routes',
      'route',
      'route-landmarks',
    ]) {
      adapter.setSource(source, EMPTY_COLLECTION);
    }
    adapter.addLayer({
      id: 'route-zones-fill',
      type: 'fill',
      source: 'route-zones',
      paint: { 'fill-color': ZONE_COLOR, 'fill-opacity': 0.08 },
    });
    adapter.addLayer({
      id: 'route-zones-outline',
      type: 'line',
      source: 'route-zones',
      paint: { 'line-color': ZONE_COLOR, 'line-width': 1, 'line-opacity': 0.5 },
    });
    adapter.addLayer({
      id: 'route-reference',
      type: 'line',
      source: 'route-reference',
      layout: { 'line-cap': 'round', 'line-join': 'round' },
      paint: { 'line-color': REFERENCE_COLOR, 'line-width': 2, 'line-opacity': 0.7 },
    });
    adapter.addLayer({
      id: 'route-opposite',
      type: 'line',
      source: 'route-opposite',
      layout: { 'line-cap': 'round', 'line-join': 'round' },
      paint: { 'line-color': OPPOSITE_COLOR, 'line-width': 3, 'line-dasharray': [2, 1.5] },
    });
    adapter.addLayer({
      id: 'routes-inbound',
      type: 'line',
      source: 'routes',
      filter: ['==', ['get', 'direction'], 'Inbound'],
      layout: { 'line-cap': 'round', 'line-join': 'round' },
      paint: {
        'line-color': ROUTE_INBOUND_COLOR,
        'line-width': 4,
        'line-opacity': 0.6,
        'line-dasharray': [2, 1.5],
      },
    });
    adapter.addLayer({
      id: 'routes-outbound',
      type: 'line',
      source: 'routes',
      filter: ['==', ['get', 'direction'], 'Outbound'],
      layout: { 'line-cap': 'round', 'line-join': 'round' },
      paint: { 'line-color': ROUTE_COLOR, 'line-width': 5, 'line-opacity': 0.85 },
    });
    adapter.addLayer({
      id: 'route',
      type: 'line',
      source: 'route',
      layout: { 'line-cap': 'round', 'line-join': 'round' },
      paint: { 'line-color': ROUTE_COLOR, 'line-width': 5, 'line-opacity': 0.85 },
    });
    adapter.addLayer({
      id: 'route-landmarks',
      type: 'circle',
      source: 'route-landmarks',
      paint: {
        'circle-radius': 6,
        'circle-color': ['case', ['get', 'flagged'], FLAGGED_COLOR, '#FFFFFF'],
        'circle-stroke-color': ['case', ['get', 'flagged'], FLAGGED_COLOR, LANDMARK_COLOR],
        'circle-stroke-width': 2,
      },
    });
    adapter.addLayer({
      id: 'route-landmarks-label',
      type: 'symbol',
      source: 'route-landmarks',
      layout: {
        'text-field': ['get', 'label'],
        'text-font': [MAP_LABEL_FONT],
        'text-size': 12,
        'text-offset': [0, 1.2],
        'text-anchor': 'top',
        'text-max-width': 12,
      },
      paint: {
        'text-color': LANDMARK_COLOR,
        'text-halo-color': '#FFFFFF',
        'text-halo-width': 1.5,
      },
    });
  }

  showZones(zones: readonly ZoneResponse[]): void {
    this.adapter.setSource('route-zones', routeZonesCollection(zones));
  }

  showReference(positions: readonly LngLat[] | null): void {
    this.adapter.setSource('route-reference', singleLineCollection(positions));
  }

  showOpposite(positions: readonly LngLat[] | null): void {
    this.adapter.setSource('route-opposite', singleLineCollection(positions));
  }

  showRoutes(lines: readonly DirectedLine[]): void {
    this.adapter.setSource('routes', directedLinesCollection(lines));
  }

  showRoute(positions: readonly LngLat[] | null): void {
    this.adapter.setSource('route', singleLineCollection(positions));
  }

  showLandmarks(
    landmarks: readonly RouteLandmarkDraft[],
    flagged: ReadonlySet<number> = new Set(),
  ): void {
    this.adapter.setSource('route-landmarks', landmarkCollection(landmarks, flagged));
  }

  fit(lines: readonly (readonly LngLat[])[]): boolean {
    return fitLines(this.adapter, lines);
  }
}
