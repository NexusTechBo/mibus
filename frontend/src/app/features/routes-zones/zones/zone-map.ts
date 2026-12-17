import { ZoneResponse } from '../../../api/models/zone-response';
import {
  boundsOf,
  EMPTY_COLLECTION,
  FeatureCollection,
  featureCollection,
  LineShape,
  LngLat,
  PolygonShape,
} from '../../../shared/map/geojson';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { MAP_LABEL_FONT } from '../../../shared/map/map-style';

const ZONE_COLOR = '#0E6B55';
const ZONE_OUTLINE_COLOR = '#0A4F3F';
const HIGHLIGHT_COLOR = '#D9443A';
const REVIEW_COLOR = '#7A4F00';
const ARCHIVED_COLOR = '#5A6662';
const LABEL_COLOR = '#0F1A17';
const FIT_PADDING = 48;

export interface ZoneFeatureProperties {
  id: string;
  name: string;
  highlighted: boolean;
}

export interface ZoneMapState {
  hiddenId: string | null;
  highlightedId: string | null;
}

export function zoneRing(zone: Pick<ZoneResponse, 'geometry'>): LngLat[] {
  return (zone.geometry.coordinates[0] ?? []).map(([lng, lat]) => [lng, lat] as LngLat);
}

export function zonePolygon(zone: Pick<ZoneResponse, 'geometry'>): PolygonShape {
  return { type: 'Polygon', coordinates: [zoneRing(zone)] };
}

export function zoneCollection(
  zones: readonly ZoneResponse[],
  state: ZoneMapState,
): FeatureCollection<PolygonShape, ZoneFeatureProperties> {
  return featureCollection(
    zones
      .filter((zone) => zone.id !== state.hiddenId && zoneRing(zone).length >= 4)
      .map((zone) => ({
        type: 'Feature',
        geometry: zonePolygon(zone),
        properties: { id: zone.id, name: zone.name, highlighted: zone.id === state.highlightedId },
      })),
  );
}

export function reviewCollection(
  positions: readonly LngLat[] | null,
): FeatureCollection<LineShape, Record<string, never>> {
  return featureCollection(
    positions && positions.length >= 2
      ? [
          {
            type: 'Feature',
            geometry: { type: 'LineString', coordinates: [...positions] },
            properties: {},
          },
        ]
      : [],
  );
}

export class ZoneMap {
  constructor(
    private readonly adapter: MapAdapter,
    onZoneClick: (zoneId: string) => void,
  ) {
    adapter.setSource('zones', EMPTY_COLLECTION);
    adapter.setSource('zone-review', EMPTY_COLLECTION);
    adapter.setSource('zone-archived', EMPTY_COLLECTION);
    adapter.addLayer({
      id: 'zones-fill',
      type: 'fill',
      source: 'zones',
      paint: {
        'fill-color': ['case', ['get', 'highlighted'], HIGHLIGHT_COLOR, ZONE_COLOR],
        'fill-opacity': ['case', ['get', 'highlighted'], 0.3, 0.15],
      },
    });
    adapter.addLayer({
      id: 'zones-outline',
      type: 'line',
      source: 'zones',
      layout: { 'line-join': 'round' },
      paint: {
        'line-color': ['case', ['get', 'highlighted'], HIGHLIGHT_COLOR, ZONE_OUTLINE_COLOR],
        'line-width': ['case', ['get', 'highlighted'], 3, 1.5],
      },
    });
    adapter.addLayer({
      id: 'zone-archived',
      type: 'line',
      source: 'zone-archived',
      layout: { 'line-join': 'round', 'line-cap': 'round' },
      paint: { 'line-color': ARCHIVED_COLOR, 'line-width': 2.5, 'line-dasharray': [1, 2] },
    });
    adapter.addLayer({
      id: 'zone-review',
      type: 'line',
      source: 'zone-review',
      layout: { 'line-join': 'round', 'line-cap': 'round' },
      paint: { 'line-color': REVIEW_COLOR, 'line-width': 2.5, 'line-dasharray': [2, 2] },
    });
    adapter.addLayer({
      id: 'zones-label',
      type: 'symbol',
      source: 'zones',
      layout: {
        'text-field': ['get', 'name'],
        'text-font': [MAP_LABEL_FONT],
        'text-size': 13,
        'text-max-width': 10,
      },
      paint: { 'text-color': LABEL_COLOR, 'text-halo-color': '#FFFFFF', 'text-halo-width': 1.5 },
    });
    adapter.onFeatureClick('zones-fill', (properties) => {
      if (typeof properties['id'] === 'string') {
        onZoneClick(properties['id']);
      }
    });
  }

  show(zones: readonly ZoneResponse[], state: ZoneMapState): void {
    this.adapter.setSource('zones', zoneCollection(zones, state));
  }

  showReview(positions: readonly LngLat[] | null): void {
    this.adapter.setSource('zone-review', reviewCollection(positions));
  }

  showArchived(positions: readonly LngLat[] | null): void {
    this.adapter.setSource('zone-archived', reviewCollection(positions));
  }

  fit(rings: readonly (readonly LngLat[])[]): void {
    const bounds = boundsOf(rings);
    if (bounds) {
      this.adapter.fitBounds(bounds, FIT_PADDING);
    }
  }
}
