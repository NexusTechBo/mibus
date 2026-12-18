import { Direction } from '../../api/models/direction';
import { LineStringGeometry } from '../../api/models/line-string-geometry';
import { PublicRouteResponse } from '../../api/models/public-route-response';
import {
  boundsOf,
  EMPTY_COLLECTION,
  Feature,
  FeatureCollection,
  featureCollection,
  LineShape,
  LngLat,
  PointShape,
} from '../../shared/map/geojson';
import { MapAdapter } from '../../shared/map/map-adapter';
import { MAP_LABEL_FONT } from '../../shared/map/map-style';
import { throttle, Throttled } from '../../shared/map/throttle';
import { LiveBus } from './live-bus';
import { BusStatus } from './live-indicators';

export type MarkerStatus = BusStatus | 'alert';

export const BUS_UPDATE_INTERVAL_MS = 1000;
export const STATUS_COLORS: Record<MarkerStatus, string> = {
  onRoute: '#F2B01E',
  offRoute: '#D9443A',
  stale: '#8A9590',
  alert: '#A11A10',
};
const ROUTE_COLOR = '#0E6B55';
const ROUTE_INBOUND_COLOR = '#0A4F3F';
const TRACK_COLOR = '#2563EB';
const BUS_LABEL_COLOR = '#3A2A00';
const FIT_PADDING = 48;

export interface BusFeatureProperties {
  busId: string;
  label: string;
  status: MarkerStatus;
  selected: boolean;
}

export function busCollection(
  buses: readonly LiveBus[],
  statusOf: (bus: LiveBus) => MarkerStatus,
  selectedId: string | null,
): FeatureCollection<PointShape, BusFeatureProperties> {
  return featureCollection(
    buses.map((bus) => ({
      type: 'Feature',
      geometry: { type: 'Point', coordinates: [bus.lng, bus.lat] },
      properties: {
        busId: bus.busId,
        label: bus.internalNumber ?? '?',
        status: statusOf(bus),
        selected: bus.busId === selectedId,
      },
    })),
  );
}

export function routeCollection(
  routes: readonly PublicRouteResponse[],
  directions: readonly Direction[],
): FeatureCollection<LineShape, { direction: Direction }> {
  return featureCollection(
    routes
      .filter((route) => directions.includes(route.direction))
      .map((route) => lineFeature(route.geometry, { direction: route.direction })),
  );
}

export function trackCollection(
  geometry: LineStringGeometry | null | undefined,
): FeatureCollection<LineShape, Record<string, never>> {
  return featureCollection(geometry ? [lineFeature(geometry, {})] : []);
}

function lineFeature<P>(geometry: LineStringGeometry, properties: P): Feature<LineShape, P> {
  return {
    type: 'Feature',
    geometry: {
      type: 'LineString',
      coordinates: geometry.coordinates.map(([lng, lat]) => [lng, lat] as LngLat),
    },
    properties,
  };
}

export class MonitoringMap {
  private readonly pushBuses: Throttled<FeatureCollection>;
  private fittedKey: string | null = null;

  constructor(
    private readonly adapter: MapAdapter,
    onBusClick: (busId: string) => void,
  ) {
    adapter.setSource('routes', EMPTY_COLLECTION);
    adapter.setSource('track', EMPTY_COLLECTION);
    adapter.setSource('buses', EMPTY_COLLECTION);
    adapter.addLayer({
      id: 'route-inbound',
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
      id: 'route-outbound',
      type: 'line',
      source: 'routes',
      filter: ['==', ['get', 'direction'], 'Outbound'],
      layout: { 'line-cap': 'round', 'line-join': 'round' },
      paint: { 'line-color': ROUTE_COLOR, 'line-width': 5, 'line-opacity': 0.85 },
    });
    adapter.addLayer({
      id: 'track',
      type: 'line',
      source: 'track',
      layout: { 'line-cap': 'round', 'line-join': 'round' },
      paint: { 'line-color': TRACK_COLOR, 'line-width': 4, 'line-opacity': 0.85 },
    });
    adapter.addLayer({
      id: 'buses',
      type: 'circle',
      source: 'buses',
      layout: {
        'circle-sort-key': [
          'case',
          ['get', 'selected'],
          2,
          ['==', ['get', 'status'], 'alert'],
          1,
          0,
        ],
      },
      paint: {
        'circle-radius': [
          'interpolate',
          ['linear'],
          ['zoom'],
          10,
          ['case', ['==', ['get', 'status'], 'alert'], 7, 5],
          13,
          ['case', ['==', ['get', 'status'], 'alert'], 11, 9],
          16,
          ['case', ['==', ['get', 'status'], 'alert'], 15, 13],
        ],
        'circle-color': [
          'match',
          ['get', 'status'],
          'alert',
          STATUS_COLORS.alert,
          'offRoute',
          STATUS_COLORS.offRoute,
          'stale',
          STATUS_COLORS.stale,
          STATUS_COLORS.onRoute,
        ],
        'circle-stroke-color': ['case', ['get', 'selected'], '#0F1A17', '#FFFFFF'],
        'circle-stroke-width': ['case', ['get', 'selected'], 3, 2],
      },
    });
    adapter.addLayer({
      id: 'bus-labels',
      type: 'symbol',
      source: 'buses',
      minzoom: 12,
      layout: {
        'text-field': ['get', 'label'],
        'text-font': [MAP_LABEL_FONT],
        'text-size': 11,
        'text-allow-overlap': false,
        'text-ignore-placement': false,
        'symbol-sort-key': [
          'case',
          ['get', 'selected'],
          0,
          ['==', ['get', 'status'], 'alert'],
          1,
          2,
        ],
      },
      paint: {
        'text-color': ['match', ['get', 'status'], 'onRoute', BUS_LABEL_COLOR, '#FFFFFF'],
      },
    });
    adapter.onFeatureClick('buses', (properties) => {
      const busId = properties['busId'];
      if (typeof busId === 'string') {
        onBusClick(busId);
      }
    });
    this.pushBuses = throttle(
      (collection) => adapter.setSource('buses', collection),
      BUS_UPDATE_INTERVAL_MS,
    );
  }

  setBuses(collection: FeatureCollection): void {
    this.pushBuses(collection);
  }

  setRoutes(collection: FeatureCollection<LineShape>, fitKey: string | null): void {
    this.adapter.setSource('routes', collection);
    if (fitKey === null || fitKey === this.fittedKey) {
      return;
    }
    const bounds = boundsOf(collection.features.map((feature) => feature.geometry.coordinates));
    if (bounds) {
      this.adapter.fitBounds(bounds, FIT_PADDING);
      this.fittedKey = fitKey;
    }
  }

  setTrack(collection: FeatureCollection): void {
    this.adapter.setSource('track', collection);
  }

  destroy(): void {
    this.pushBuses.cancel();
  }
}
