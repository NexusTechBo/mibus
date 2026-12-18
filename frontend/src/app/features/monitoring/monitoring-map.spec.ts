import { PublicRouteResponse } from '../../api/models/public-route-response';
import { FakeMapAdapter } from '../../testing/fake-map-adapter';
import { LiveBus } from './live-bus';
import {
  BUS_UPDATE_INTERVAL_MS,
  busCollection,
  MonitoringMap,
  routeCollection,
  trackCollection,
} from './monitoring-map';

function route(direction: PublicRouteResponse['direction']): PublicRouteResponse {
  return {
    id: `ruta-${direction}`,
    direction,
    fromName: null,
    toName: null,
    lengthM: 4535,
    version: 1,
    landmarks: [],
    geometry: {
      type: 'LineString',
      coordinates: [
        [-66.2, -17.4],
        [-66.1, -17.35],
      ],
    },
  };
}

const bus = (busId: string, internalNumber: string | null) =>
  ({ busId, internalNumber, lat: -17.39, lng: -66.15 }) as LiveBus;

describe('MonitoringMap', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-12-15T12:00:00Z'));
  });

  afterEach(() => vi.useRealTimers());

  it('crea las fuentes y capas y avisa el bus tocado', () => {
    const adapter = new FakeMapAdapter();
    const clicked: string[] = [];
    new MonitoringMap(adapter, (busId) => clicked.push(busId));

    expect([...adapter.sources.keys()]).toEqual(['routes', 'track', 'buses']);
    expect(adapter.layers).toEqual([
      'route-inbound',
      'route-outbound',
      'track',
      'buses',
      'bus-labels',
    ]);
    adapter.click('buses', { busId: 'b1' });
    adapter.click('buses', {});
    expect(clicked).toEqual(['b1']);
  });

  it('oculta los números que chocan, nunca los círculos, y prioriza el elegido y los con alerta', () => {
    const adapter = new FakeMapAdapter();
    new MonitoringMap(adapter, () => undefined);

    const labels = adapter.layerSpecs.get('bus-labels') as {
      type: string;
      source: string;
      layout: Record<string, unknown>;
    };
    expect(labels.type).toBe('symbol');
    expect(labels.source).toBe('buses');
    expect(labels.layout['text-allow-overlap']).toBe(false);
    expect(labels.layout['text-ignore-placement']).toBe(false);
    expect(labels.layout['symbol-sort-key']).toEqual([
      'case',
      ['get', 'selected'],
      0,
      ['==', ['get', 'status'], 'alert'],
      1,
      2,
    ]);

    const circles = adapter.layerSpecs.get('buses') as {
      type: string;
      layout: Record<string, unknown>;
    };
    expect(circles.type).toBe('circle');
    expect(circles.layout['circle-sort-key']).toEqual([
      'case',
      ['get', 'selected'],
      2,
      ['==', ['get', 'status'], 'alert'],
      1,
      0,
    ]);
    expect(adapter.layers.indexOf('bus-labels')).toBeGreaterThan(adapter.layers.indexOf('buses'));
  });

  it('actualiza la capa de buses como máximo una vez por segundo', () => {
    const adapter = new FakeMapAdapter();
    const map = new MonitoringMap(adapter, () => undefined);
    adapter.sourceUpdates.length = 0;

    for (let i = 0; i < 50; i++) {
      map.setBuses(busCollection([bus(`b${i}`, `${i}`)], () => 'onRoute', null));
      vi.advanceTimersByTime(100);
    }
    vi.advanceTimersByTime(BUS_UPDATE_INTERVAL_MS);

    const updates = adapter.sourceUpdates.filter((id) => id === 'buses');
    expect(updates.length).toBeGreaterThanOrEqual(5);
    expect(updates.length).toBeLessThanOrEqual(6);
    const last = adapter.sources.get('buses') as ReturnType<typeof busCollection>;
    expect(last.features[0].properties.busId).toBe('b49');
  });

  it('encuadra la ruta una sola vez por línea', () => {
    const adapter = new FakeMapAdapter();
    const map = new MonitoringMap(adapter, () => undefined);
    const routes = routeCollection([route('Outbound'), route('Inbound')], ['Outbound', 'Inbound']);

    map.setRoutes(routes, 'linea-1');
    map.setRoutes(routes, 'linea-1');
    map.setRoutes(routeCollection([], ['Outbound']), null);
    map.setRoutes(routes, 'linea-2');

    expect(adapter.fitted).toEqual([
      [
        [-66.2, -17.4],
        [-66.1, -17.35],
      ],
      [
        [-66.2, -17.4],
        [-66.1, -17.35],
      ],
    ]);
  });

  it('deja de enviar actualizaciones pendientes al destruirse', () => {
    const adapter = new FakeMapAdapter();
    const map = new MonitoringMap(adapter, () => undefined);
    map.setBuses(busCollection([], () => 'onRoute', null));
    map.setBuses(busCollection([bus('b1', '1')], () => 'onRoute', null));
    map.destroy();
    vi.advanceTimersByTime(BUS_UPDATE_INTERVAL_MS * 2);

    const last = adapter.sources.get('buses') as ReturnType<typeof busCollection>;
    expect(last.features).toEqual([]);
  });
});

describe('colecciones GeoJSON', () => {
  it('marca el estado, el interno y el bus seleccionado', () => {
    const collection = busCollection(
      [bus('b1', '12'), bus('b2', null)],
      (item) => (item.busId === 'b1' ? 'offRoute' : 'stale'),
      'b2',
    );
    expect(collection.features.map((feature) => feature.properties)).toEqual([
      { busId: 'b1', label: '12', status: 'offRoute', selected: false },
      { busId: 'b2', label: '?', status: 'stale', selected: true },
    ]);
    expect(collection.features[0].geometry.coordinates).toEqual([-66.15, -17.39]);
  });

  it('filtra la ruta por sentido y arma el rastro', () => {
    expect(
      routeCollection([route('Outbound'), route('Inbound')], ['Inbound']).features.map(
        (feature) => feature.properties.direction,
      ),
    ).toEqual(['Inbound']);
    expect(trackCollection(null).features).toEqual([]);
    expect(trackCollection(route('Outbound').geometry).features).toHaveLength(1);
  });
});
