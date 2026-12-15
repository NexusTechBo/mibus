import { LiveBus } from './live-bus';
import {
  busStatus,
  directionSpacing,
  formatAgo,
  formatDistance,
  formatHeadway,
  gapsAlongRoute,
  isStale,
  median,
  speedForGapKmh,
} from './live-indicators';

const NOW = Date.parse('2026-12-15T14:00:00Z');

function bus(busId: string, overrides: Partial<LiveBus> = {}): LiveBus {
  return {
    busId,
    lineId: 'linea',
    direction: 'Outbound',
    lat: -17.39,
    lng: -66.15,
    speedKmh: 18,
    heading: null,
    recordedAt: new Date(NOW).toISOString(),
    recordedAtMs: NOW,
    internalNumber: busId,
    plate: null,
    progressM: 0,
    routeLengthM: 10_000,
    avgSpeedKmh: 18,
    occupancy: null,
    offRoute: false,
    offRouteM: null,
    shiftId: `turno-${busId}`,
    tripSequence: 1,
    driverName: null,
    updatedAt: NOW,
    ...overrides,
  };
}

const at = (busId: string, progressM: number, direction: LiveBus['direction'] = 'Outbound') =>
  bus(busId, { progressM, direction });

describe('estado del bus', () => {
  it('está sin actualizar a los 25 s en movimiento y a los 45 s detenido o sin velocidad', () => {
    const moving = bus('1', { speedKmh: 20, recordedAtMs: NOW - 25_000 });
    expect(isStale(moving, NOW, 0)).toBe(false);
    expect(isStale(moving, NOW + 1, 0)).toBe(true);

    const stopped = bus('2', { speedKmh: 2, recordedAtMs: NOW - 45_000 });
    expect(isStale(stopped, NOW, 0)).toBe(false);
    expect(isStale(stopped, NOW + 1, 0)).toBe(true);
    expect(isStale(bus('3', { speedKmh: null, recordedAtMs: NOW - 30_000 }), NOW, 0)).toBe(false);
  });

  it('descuenta el desfase del reloj del equipo', () => {
    const fresh = bus('1', { speedKmh: 20, recordedAtMs: NOW });
    expect(isStale(fresh, NOW + 13 * 60_000, 0)).toBe(true);
    expect(isStale(fresh, NOW + 13 * 60_000, -13 * 60_000)).toBe(false);
    expect(
      isStale(
        bus('2', { speedKmh: 20, recordedAtMs: NOW - 60_000 }),
        NOW - 13 * 60_000,
        13 * 60_000,
      ),
    ).toBe(true);
  });

  it('sin actualizar tiene prioridad sobre fuera de ruta', () => {
    expect(busStatus(bus('1'), NOW, 0)).toBe('onRoute');
    expect(busStatus(bus('1', { offRoute: true }), NOW, 0)).toBe('offRoute');
    expect(busStatus(bus('1', { offRoute: true, recordedAtMs: NOW - 60_000 }), NOW, 0)).toBe(
      'stale',
    );
  });
});

describe('separación entre buses', () => {
  it('usa la velocidad media, si no la del GPS, si no 10 km/h, acotada a 10–60', () => {
    expect(speedForGapKmh({ avgSpeedKmh: 30, speedKmh: 50 })).toBe(30);
    expect(speedForGapKmh({ avgSpeedKmh: null, speedKmh: 50 })).toBe(50);
    expect(speedForGapKmh({ avgSpeedKmh: null, speedKmh: null })).toBe(10);
    expect(speedForGapKmh({ avgSpeedKmh: 3, speedKmh: null })).toBe(10);
    expect(speedForGapKmh({ avgSpeedKmh: 90, speedKmh: null })).toBe(60);
  });

  it('ordena por avance y convierte cada separación en tiempo con la velocidad del de atrás', () => {
    const gaps = gapsAlongRoute([
      at('c', 3000),
      bus('a', { progressM: 0, avgSpeedKmh: 36 }),
      at('b', 1800),
      bus('fuera', { progressM: null }),
    ]);
    expect(gaps.map((gap) => [gap.behind.busId, gap.ahead.busId, gap.gapM])).toEqual([
      ['a', 'b', 1800],
      ['b', 'c', 1200],
    ]);
    expect(gaps[0].gapSeconds).toBe(180);
    expect(gaps[1].gapSeconds).toBe(240);
  });

  it('calcula la mediana', () => {
    expect(median([])).toBeNull();
    expect(median([5, 1, 3])).toBe(3);
    expect(median([4, 1, 3, 2])).toBe(2.5);
  });
});

describe('directionSpacing', () => {
  const usable = () => true;

  it('necesita al menos 3 buses en el sentido para estimar la frecuencia', () => {
    const result = directionSpacing(
      'Outbound',
      [at('a', 0), at('b', 1000), at('c', 500, 'Inbound')],
      usable,
    );
    expect(result).toMatchObject({ busCount: 2, headwaySeconds: null, bunched: [], longGaps: [] });
  });

  it('da la mediana de las separaciones como frecuencia', () => {
    const result = directionSpacing(
      'Outbound',
      [at('a', 0), at('b', 1500), at('c', 3000), at('d', 6000)],
      usable,
    );
    expect(result.headwaySeconds).toBe(300);
    expect(formatHeadway(result.headwaySeconds)).toBe('cada ~5 min');
  });

  it('detecta amontonamientos (≤ ¼ de la frecuencia, mínimo 1 min)', () => {
    const result = directionSpacing(
      'Outbound',
      [at('a', 0), at('b', 1500), at('c', 3000), at('d', 3150), at('e', 4650)],
      usable,
    );
    expect(result.headwaySeconds).toBe(300);
    expect(result.bunched.map((gap) => [gap.behind.busId, gap.ahead.busId])).toEqual([['c', 'd']]);
    expect(result.longGaps).toEqual([]);
  });

  it('detecta huecos largos (≥ 2× la frecuencia y al menos 5 min más)', () => {
    const result = directionSpacing(
      'Outbound',
      [at('a', 0), at('b', 1500), at('c', 3000), at('d', 4500), at('e', 9000)],
      usable,
    );
    expect(result.headwaySeconds).toBe(300);
    expect(result.longGaps.map((gap) => [gap.behind.busId, gap.ahead.busId])).toEqual([['d', 'e']]);
    expect(result.longGaps[0].gapSeconds).toBe(900);
  });

  it('ignora los buses que no se pueden usar (sin actualizar o fuera de ruta)', () => {
    const buses = [at('a', 0), at('b', 1500), at('c', 3000), at('viejo', 3100)];
    const result = directionSpacing('Outbound', buses, (item) => item.busId !== 'viejo');
    expect(result.busCount).toBe(3);
    expect(result.bunched).toEqual([]);
  });
});

describe('formatos', () => {
  it('muestra distancias, antigüedad y frecuencia en español', () => {
    expect(formatDistance(250)).toBe('250 m');
    expect(formatDistance(1100)).toBe('1,1 km');
    expect(formatAgo(4_000)).toBe('hace 4 s');
    expect(formatAgo(125_000)).toBe('hace 2 min');
    expect(formatAgo(3_780_000)).toBe('hace 1 h 3 min');
    expect(formatHeadway(null)).toBe('—');
    expect(formatHeadway(20)).toBe('cada ~1 min');
  });
});
