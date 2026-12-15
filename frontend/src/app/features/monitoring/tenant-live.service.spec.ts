import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HubConnection, HubConnectionState } from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { AdminLiveBusResponse } from '../../api/models/admin-live-bus-response';
import { provideApiClient } from '../../core/api/provide-api-client';
import { SessionStore } from '../../core/auth/session.store';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { busStatus } from './live-indicators';
import { BusMoved, BusRemoved } from './live-bus';
import {
  LINE_NOT_FOUND_PREFIX,
  LIVE_HUB_FACTORY,
  TenantLiveService,
  UNKNOWN_BUS_DEBOUNCE_MS,
} from './tenant-live.service';

const API = 'http://api.test';
const LINE = 'linea-105';
const OTHER_LINE = 'linea-200';
const NOW = new Date('2026-12-15T14:00:00Z').getTime();

type Handler = (payload: never) => void;

class FakeHub {
  readonly handlers = new Map<string, Handler>();
  readonly invocations: string[] = [];
  readonly calls: string[] = [];
  missingLines = new Set<string>();
  state = HubConnectionState.Disconnected;
  photo: BusMoved[] = [];
  joinGate: Promise<void> | null = null;
  startError: Error | null = null;
  stopCalls = 0;
  private reconnecting?: () => void;
  private reconnected?: () => void;
  private closed?: (error?: Error) => void;

  constructor(readonly url: string) {}

  async start(): Promise<void> {
    if (this.startError) {
      throw this.startError;
    }
    this.state = HubConnectionState.Connected;
  }
  async stop(): Promise<void> {
    this.stopCalls += 1;
    const wasConnected = this.state !== HubConnectionState.Disconnected;
    this.state = HubConnectionState.Disconnected;
    if (wasConnected) {
      this.closed?.();
    }
  }
  on(method: string, handler: Handler): void {
    this.handlers.set(method, handler);
  }
  onreconnecting(callback: () => void): void {
    this.reconnecting = callback;
  }
  onreconnected(callback: () => void): void {
    this.reconnected = callback;
  }
  onclose(callback: (error?: Error) => void): void {
    this.closed = callback;
  }
  async invoke(method: string, ...args: unknown[]): Promise<unknown> {
    this.invocations.push(method);
    this.calls.push([method, ...args].join(' '));
    if (method === 'JoinTenantLine' && this.missingLines.has(args[0] as string)) {
      throw new Error(
        `An unexpected error occurred invoking 'JoinTenantLine' on the server. HubException: ${LINE_NOT_FOUND_PREFIX}La línea no existe o no es de su central.`,
      );
    }
    if (method === 'JoinTenant' || method === 'JoinTenantLine') {
      await this.joinGate;
      return this.photo.filter((item) => method === 'JoinTenant' || item.lineId === args[0]);
    }
    return undefined;
  }

  emit(method: 'BusMoved', payload: BusMoved): void;
  emit(method: 'BusRemoved', payload: BusRemoved): void;
  emit(method: string, payload: unknown): void {
    (this.handlers.get(method) as (value: unknown) => void)(payload);
  }
  simulateReconnect(): void {
    this.state = HubConnectionState.Reconnecting;
    this.reconnecting?.();
    this.state = HubConnectionState.Connected;
    this.reconnected?.();
  }
  simulateClose(): void {
    this.state = HubConnectionState.Disconnected;
    this.closed?.(new Error('se cortó'));
  }
  joins(): number {
    return this.invocations.filter((method) => method.startsWith('JoinTenant')).length;
  }
}

function iso(offsetMs: number): string {
  return new Date(NOW + offsetMs).toISOString();
}

function snapshotBus(
  busId: string,
  recordedOffsetMs: number,
  overrides: Partial<AdminLiveBusResponse> = {},
): AdminLiveBusResponse {
  return {
    busId,
    lineId: LINE,
    lineCode: '105',
    direction: 'Outbound',
    lat: -17.39,
    lng: -66.15,
    speedKmh: 20,
    heading: 90,
    recordedAt: iso(recordedOffsetMs),
    receivedAt: iso(recordedOffsetMs + 500),
    internalNumber: busId.toUpperCase(),
    plate: `P-${busId}`,
    progressM: 1000,
    routeLengthM: 4535,
    avgSpeedKmh: 18,
    occupancy: 'Seats',
    occupancyReportedAt: null,
    offRouteM: 12,
    shiftId: `turno-${busId}`,
    tripSequence: 2,
    driver: { id: `chofer-${busId}`, fullName: `Chofer ${busId}` },
    ...overrides,
  };
}

function moved(
  busId: string,
  recordedOffsetMs: number,
  overrides: Partial<BusMoved> = {},
): BusMoved {
  return {
    busId,
    lineId: LINE,
    direction: 'Outbound',
    lat: -17.38,
    lng: -66.14,
    speedKmh: 25,
    heading: 90,
    recordedAt: iso(recordedOffsetMs),
    internalNumber: busId.toUpperCase(),
    plate: `P-${busId}`,
    progressM: 1500,
    routeLengthM: 4535,
    avgSpeedKmh: 19,
    occupancy: 'Full',
    routeId: 'ruta-ida',
    ...overrides,
  };
}

describe('TenantLiveService', () => {
  let hubs: FakeHub[];
  let failingStarts: number;
  let renewed: Subject<Date>;
  const serverClockOffset = signal(0);
  let http: HttpTestingController;
  let service: TenantLiveService;

  const flush = () => vi.advanceTimersByTimeAsync(0);
  const liveRequests = () => http.match((request) => request.url === `${API}/admin/live`);
  const hub = (index = hubs.length - 1) => hubs[index];
  const ids = () =>
    service
      .buses()
      .map((bus) => bus.busId)
      .sort();

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(NOW);
    hubs = [];
    failingStarts = 0;
    renewed = new Subject<Date>();
    serverClockOffset.set(0);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideApiClient(),
        TenantLiveService,
        { provide: API_BASE_URL, useValue: API },
        {
          provide: SessionStore,
          useValue: {
            renewed$: renewed.asObservable(),
            serverClockOffsetMs: serverClockOffset.asReadonly(),
          },
        },
        {
          provide: LIVE_HUB_FACTORY,
          useValue: (url: string) => {
            const created = new FakeHub(url);
            if (failingStarts > 0) {
              failingStarts -= 1;
              created.startError = new Error('negotiate 500');
            }
            hubs.push(created);
            return created as unknown as HubConnection;
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(TenantLiveService);
  });

  afterEach(async () => {
    await service.stop();
    http.verify();
    vi.useRealTimers();
  });

  async function startWith(snapshot: AdminLiveBusResponse[], photo: BusMoved[] = []) {
    service.setLine(LINE);
    service.start();
    hub().photo = photo;
    await flush();
    const [request] = liveRequests();
    expect(request.request.params.get('lineId')).toBe(LINE);
    request.flush(snapshot);
  }

  it('se une a la central por el hub y combina la foto de /admin/live con BusMoved', async () => {
    await startWith([snapshotBus('a', -2000), snapshotBus('b', -1000)]);

    expect(hub().url).toBe(`${API}/hubs/tracking`);
    expect(hub().joins()).toBe(1);
    expect(service.hubStatus()).toBe('connected');
    expect(service.snapshotStatus()).toBe('ready');
    expect(ids()).toEqual(['a', 'b']);

    hub().emit('BusMoved', moved('a', 0));

    const bus = service.bus('a')!;
    expect(bus.lat).toBe(-17.38);
    expect(bus.occupancy).toBe('Full');
    expect(bus.driverName).toBe('Chofer a');
    expect(bus.shiftId).toBe('turno-a');
    expect(bus.tripSequence).toBe(2);
    expect(service.lastUpdateAt()).toBe(NOW);
  });

  it('descarta eventos viejos, repetidos y de otras líneas', async () => {
    await startWith([snapshotBus('a', 0)]);

    hub().emit('BusMoved', moved('a', -5000, { lat: -1 }));
    hub().emit('BusMoved', moved('a', 0, { lat: -2 }));
    hub().emit('BusMoved', moved('z', 1000, { lineId: OTHER_LINE }));

    expect(service.bus('a')!.lat).toBe(-17.39);
    expect(ids()).toEqual(['a']);
  });

  it('no deja que la foto pise una posición más nueva llegada por el hub', async () => {
    service.setLine(LINE);
    service.start();
    await flush();
    hub().emit('BusMoved', moved('a', 3000, { lat: -5 }));
    liveRequests()[0].flush([snapshotBus('a', 0, { lat: -6 })]);

    const bus = service.bus('a')!;
    expect(bus.lat).toBe(-5);
    expect(bus.driverName).toBe('Chofer a');
    expect(bus.shiftId).toBe('turno-a');
  });

  it('conserva un bus llegado por el hub después de pedir la foto aunque la foto no lo traiga', async () => {
    service.setLine(LINE);
    service.start();
    await flush();
    vi.advanceTimersByTime(100);
    hub().emit('BusMoved', moved('nuevo', 0));
    liveRequests()[0].flush([snapshotBus('a', 0)]);

    expect(ids()).toEqual(['a', 'nuevo']);
    vi.advanceTimersByTime(UNKNOWN_BUS_DEBOUNCE_MS);
    liveRequests()[0].flush([snapshotBus('a', 0), snapshotBus('nuevo', 0)]);
    expect(service.bus('nuevo')!.shiftId).toBe('turno-nuevo');
  });

  it('marca fuera de ruta con offRouteM de la foto y con progressM nulo en BusMoved', async () => {
    await startWith([snapshotBus('a', 0, { offRouteM: 850 }), snapshotBus('b', 0)]);

    expect(service.bus('a')).toMatchObject({ offRoute: true, offRouteM: 850, progressM: null });
    expect(service.bus('b')!.offRoute).toBe(false);

    hub().emit('BusMoved', moved('a', 1000, { progressM: null }));
    hub().emit('BusMoved', moved('b', 1000, { progressM: null }));

    expect(service.bus('a')).toMatchObject({ offRoute: true, offRouteM: 850 });
    expect(service.bus('b')).toMatchObject({ offRoute: true, offRouteM: null });

    hub().emit('BusMoved', moved('a', 2000));
    expect(service.bus('a')).toMatchObject({ offRoute: false, offRouteM: null, progressM: 1500 });
  });

  it('saca el bus con BusRemoved solo si coincide la línea y el sentido', async () => {
    await startWith([snapshotBus('a', 0), snapshotBus('b', 0)]);

    hub().emit('BusRemoved', {
      busId: 'a',
      lineId: LINE,
      direction: 'Inbound',
      reason: 'ShiftEnded',
    });
    hub().emit('BusRemoved', {
      busId: 'a',
      lineId: OTHER_LINE,
      direction: 'Outbound',
      reason: 'ShiftEnded',
    });
    expect(ids()).toEqual(['a', 'b']);

    hub().emit('BusRemoved', {
      busId: 'a',
      lineId: LINE,
      direction: 'Outbound',
      reason: 'ShiftEnded',
    });
    expect(ids()).toEqual(['b']);
  });

  it('al cambiar de sentido conserva el turno y el chofer y suma la vuelta, sin releer la foto', async () => {
    await startWith([snapshotBus('a', 0)]);

    hub().emit('BusRemoved', {
      busId: 'a',
      lineId: LINE,
      direction: 'Outbound',
      reason: 'DirectionChanged',
    });
    expect(ids()).toEqual([]);
    hub().emit('BusMoved', moved('a', 5000, { direction: 'Inbound' }));

    expect(service.bus('a')).toMatchObject({
      direction: 'Inbound',
      shiftId: 'turno-a',
      driverName: 'Chofer a',
      tripSequence: 3,
    });
    vi.advanceTimersByTime(UNKNOWN_BUS_DEBOUNCE_MS * 2);
    expect(liveRequests()).toHaveLength(0);
  });

  it('un bus desconocido vuelve a pedir /admin/live una sola vez tras ~2 s', async () => {
    await startWith([snapshotBus('a', 0)]);

    hub().emit('BusMoved', moved('x', 1000));
    hub().emit('BusMoved', moved('y', 1000));
    vi.advanceTimersByTime(1000);
    hub().emit('BusMoved', moved('x', 2000));

    expect(service.bus('x')).toMatchObject({ shiftId: null, driverName: null });
    vi.advanceTimersByTime(UNKNOWN_BUS_DEBOUNCE_MS - 1001);
    expect(liveRequests()).toHaveLength(0);
    vi.advanceTimersByTime(1);

    const requests = liveRequests();
    expect(requests).toHaveLength(1);
    requests[0].flush([snapshotBus('a', 0), snapshotBus('x', 2000), snapshotBus('y', 1000)]);

    expect(service.bus('x')!.driverName).toBe('Chofer x');
    expect(service.bus('y')!.shiftId).toBe('turno-y');
  });

  it('tras un BusRemoved por fin de turno, la siguiente posición del bus relee la foto', async () => {
    await startWith([snapshotBus('a', 0)]);

    hub().emit('BusRemoved', {
      busId: 'a',
      lineId: LINE,
      direction: 'Outbound',
      reason: 'ShiftEnded',
    });
    hub().emit('BusMoved', moved('a', 60_000));
    expect(service.bus('a')!.shiftId).toBeNull();

    vi.advanceTimersByTime(UNKNOWN_BUS_DEBOUNCE_MS);
    liveRequests()[0].flush([
      snapshotBus('a', 60_000, { shiftId: 'turno-nuevo', tripSequence: 1 }),
    ]);
    expect(service.bus('a')).toMatchObject({ shiftId: 'turno-nuevo', tripSequence: 1 });
  });

  it('con 503 muestra "no disponible" y reintenta respetando Retry-After', async () => {
    service.setLine(LINE);
    service.start();
    await flush();
    liveRequests()[0].flush(
      { type: 'live-unavailable', status: 503 },
      { status: 503, statusText: 'Service Unavailable', headers: { 'Retry-After': '7' } },
    );

    expect(service.snapshotStatus()).toBe('unavailable');
    vi.advanceTimersByTime(6999);
    expect(liveRequests()).toHaveLength(0);
    vi.advanceTimersByTime(1);

    liveRequests()[0].flush(
      { type: 'live-unavailable', status: 503 },
      { status: 503, statusText: 'Service Unavailable' },
    );
    vi.advanceTimersByTime(4999);
    expect(liveRequests()).toHaveLength(0);
    vi.advanceTimersByTime(1);

    liveRequests()[0].flush([snapshotBus('a', 0)]);
    expect(service.snapshotStatus()).toBe('ready');
    expect(ids()).toEqual(['a']);
  });

  it('reintenta con espera creciente si /admin/live falla por otro motivo', async () => {
    service.setLine(LINE);
    service.start();
    await flush();
    liveRequests()[0].flush(null, { status: 500, statusText: 'Error' });
    expect(service.snapshotStatus()).toBe('error');

    vi.advanceTimersByTime(5000);
    liveRequests()[0].flush(null, { status: 500, statusText: 'Error' });
    vi.advanceTimersByTime(9999);
    expect(liveRequests()).toHaveLength(0);
    vi.advanceTimersByTime(1);
    liveRequests()[0].flush([]);
    expect(service.snapshotStatus()).toBe('ready');
  });

  it('al renovar la sesión abre otro hub, se une a la central y recién después cierra el viejo', async () => {
    await startWith([snapshotBus('a', 0)]);
    const old = hub();

    let releaseJoin!: () => void;
    renewed.next(new Date(NOW + 15 * 60_000));
    const next = hub();
    expect(next).not.toBe(old);
    next.joinGate = new Promise((resolve) => (releaseJoin = resolve));
    next.photo = [moved('a', 2000, { lat: -9 })];
    await flush();

    expect(next.joins()).toBe(1);
    expect(old.stopCalls).toBe(0);
    old.emit('BusMoved', moved('a', 1000, { lat: -8 }));
    expect(service.bus('a')!.lat).toBe(-8);

    releaseJoin();
    await flush();

    expect(old.stopCalls).toBe(1);
    expect(service.bus('a')!.lat).toBe(-9);
    expect(service.hubStatus()).toBe('connected');
    next.emit('BusMoved', moved('a', 3000, { lat: -10 }));
    expect(service.bus('a')!.lat).toBe(-10);
    expect(liveRequests()).toHaveLength(0);
  });

  it('si el hub nuevo no conecta, sigue con el viejo', async () => {
    await startWith([snapshotBus('a', 0)]);
    const old = hub();
    failingStarts = 1;
    renewed.next(new Date());
    await flush();

    expect(hubs).toHaveLength(2);
    expect(old.stopCalls).toBe(0);
    expect(service.hubStatus()).toBe('connected');
    old.emit('BusMoved', moved('a', 1000, { lat: -7 }));
    expect(service.bus('a')!.lat).toBe(-7);
  });

  it('tras una reconexión automática vuelve a unirse y relee la foto', async () => {
    await startWith([snapshotBus('a', 0)]);

    hub().simulateReconnect();
    await flush();

    expect(hub().joins()).toBe(2);
    expect(service.hubStatus()).toBe('connected');
    liveRequests()[0].flush([snapshotBus('a', 0)]);
  });

  it('si la conexión se cierra, abre otra con espera', async () => {
    await startWith([snapshotBus('a', 0)]);

    hub().simulateClose();
    expect(service.hubStatus()).toBe('disconnected');
    await vi.advanceTimersByTimeAsync(2000);

    expect(hubs).toHaveLength(2);
    expect(hub().joins()).toBe(1);
    expect(service.hubStatus()).toBe('connected');
    liveRequests()[0].flush([snapshotBus('a', 0)]);
  });

  it('al cambiar de línea limpia los buses y pide la foto de la línea nueva', async () => {
    await startWith([snapshotBus('a', 0)]);

    service.setLine(OTHER_LINE);
    expect(ids()).toEqual([]);
    const [request] = liveRequests();
    expect(request.request.params.get('lineId')).toBe(OTHER_LINE);
    request.flush([snapshotBus('c', 0, { lineId: OTHER_LINE })]);

    hub().emit('BusMoved', moved('a', 5000));
    expect(ids()).toEqual(['c']);
  });

  it('quita los buses sin posición hace más de 10 minutos, también los que cambiaban de sentido', async () => {
    await startWith([
      snapshotBus('a', 0),
      snapshotBus('viejo', -9.5 * 60_000),
      snapshotBus('girando', -9.5 * 60_000),
    ]);
    hub().emit('BusRemoved', {
      busId: 'girando',
      lineId: LINE,
      direction: 'Outbound',
      reason: 'DirectionChanged',
    });
    expect(service.parkedBus('girando')).not.toBeNull();

    hub().emit('BusMoved', moved('a', 59_000));
    await vi.advanceTimersByTimeAsync(60_000);

    expect(ids()).toEqual(['a']);
    expect(service.now()).toBe(NOW + 60_000);
    expect(service.parkedBus('girando')).toBeNull();
  });

  const statusOf = (busId: string) =>
    busStatus(service.bus(busId)!, service.now(), service.clockOffsetMs());

  it('marca sin señal los buses de una foto vieja sin eventos', async () => {
    await startWith([snapshotBus('a', -60_000), snapshotBus('b', -10_000)]);

    expect(statusOf('a')).toBe('stale');
    expect(statusOf('b')).toBe('onRoute');
  });

  it('con el reloj de la PC atrasado usa la hora del servidor de la sesión', async () => {
    const skew = 13 * 60_000;
    vi.setSystemTime(NOW - skew);
    serverClockOffset.set(skew);
    await startWith([snapshotBus('a', -60_000), snapshotBus('b', -10_000)]);
    await vi.advanceTimersByTimeAsync(5_000);

    expect(statusOf('a')).toBe('stale');
    expect(statusOf('b')).toBe('onRoute');
  });

  it('con el reloj de la PC adelantado no descarta ni da por viejos buses recientes', async () => {
    const skew = 13 * 60_000;
    vi.setSystemTime(NOW + skew);
    serverClockOffset.set(-skew);
    await startWith([snapshotBus('a', -60_000), snapshotBus('b', -10_000)]);
    await vi.advanceTimersByTimeAsync(5_000);

    expect(ids()).toEqual(['a', 'b']);
    expect(statusOf('a')).toBe('stale');
    expect(statusOf('b')).toBe('onRoute');
  });

  it('no revive un bus quitado con un BusMoved repetido del hub viejo', async () => {
    await startWith([snapshotBus('a', 0)]);
    hub().emit('BusMoved', moved('a', 1000));
    hub().emit('BusRemoved', {
      busId: 'a',
      lineId: LINE,
      direction: 'Outbound',
      reason: 'ShiftEnded',
    });

    hub().emit('BusMoved', moved('a', 1000));
    hub().emit('BusMoved', moved('a', 500));
    expect(ids()).toEqual([]);

    hub().emit('BusMoved', moved('a', 2000));
    expect(ids()).toEqual(['a']);
    vi.advanceTimersByTime(UNKNOWN_BUS_DEBOUNCE_MS);
    liveRequests()[0].flush([snapshotBus('a', 2000)]);
  });

  it('ignora en la foto un bus que salió después de pedirla', async () => {
    service.setLine(LINE);
    service.start();
    await flush();
    const [request] = liveRequests();
    vi.advanceTimersByTime(100);
    hub().emit('BusRemoved', {
      busId: 'a',
      lineId: LINE,
      direction: 'Outbound',
      reason: 'ShiftEnded',
    });
    request.flush([snapshotBus('a', -1000), snapshotBus('b', -1000)]);

    expect(ids()).toEqual(['b']);
  });

  it('conserva un bus desconocido aunque la foto no lo traiga', async () => {
    await startWith([snapshotBus('a', 0)]);
    hub().emit('BusMoved', moved('x', 1000));
    expect(service.bus('x')!.shiftId).toBeNull();

    vi.advanceTimersByTime(UNKNOWN_BUS_DEBOUNCE_MS);
    liveRequests()[0].flush([snapshotBus('a', 0)]);

    expect(ids()).toEqual(['a', 'x']);
  });

  it('pide la foto de nuevo si JoinTenant trae buses sin turno conocido', async () => {
    await startWith([snapshotBus('a', 0)], [moved('a', 1000), moved('nuevo', 1000)]);
    expect(service.bus('nuevo')!.shiftId).toBeNull();

    vi.advanceTimersByTime(UNKNOWN_BUS_DEBOUNCE_MS);
    const requests = liveRequests();
    expect(requests).toHaveLength(1);
    requests[0].flush([snapshotBus('a', 0), snapshotBus('nuevo', 1000)]);
    expect(service.bus('nuevo')!.driverName).toBe('Chofer nuevo');
  });

  it('si el hub viejo se cierra durante la renovación, adopta el nuevo sin abrir otro', async () => {
    await startWith([snapshotBus('a', 0)]);
    const old = hub();

    let releaseJoin!: () => void;
    renewed.next(new Date(NOW + 15 * 60_000));
    const next = hub();
    next.joinGate = new Promise((resolve) => (releaseJoin = resolve));
    await flush();

    old.simulateClose();
    expect(service.hubStatus()).toBe('disconnected');
    releaseJoin();
    await flush();

    expect(service.hubStatus()).toBe('connected');
    await vi.advanceTimersByTimeAsync(60_000);
    expect(hubs).toHaveLength(2);
    liveRequests()[0].flush([snapshotBus('a', 0)]);
    next.emit('BusMoved', moved('a', 3000, { lat: -11 }));
    expect(service.bus('a')!.lat).toBe(-11);
  });

  describe('por línea', () => {
    it('se une solo a la línea elegida y al cambiarla deja la vieja, limpia y relee la foto', async () => {
      await startWith([snapshotBus('a', 0)]);
      expect(hub().calls).toEqual([`JoinTenantLine ${LINE}`]);

      hub().photo = [moved('c', 1000, { lineId: OTHER_LINE })];
      service.setLine(OTHER_LINE);
      expect(ids()).toEqual([]);
      await flush();

      expect(hub().calls).toEqual([
        `JoinTenantLine ${LINE}`,
        `LeaveTenantLine ${LINE}`,
        `JoinTenantLine ${OTHER_LINE}`,
      ]);
      expect(ids()).toEqual(['c']);
      const [request] = liveRequests();
      expect(request.request.params.get('lineId')).toBe(OTHER_LINE);
      request.flush([snapshotBus('c', 1000, { lineId: OTHER_LINE })]);
      expect(service.bus('c')!.driverName).toBe('Chofer c');
    });

    it('sin línea elegida no se une a nada', async () => {
      service.start();
      await flush();
      expect(hub().calls).toEqual([]);
      expect(service.hubStatus()).toBe('connected');
      expect(liveRequests()).toHaveLength(0);
    });

    it('al quitar la línea deja el grupo sin unirse a la central', async () => {
      await startWith([snapshotBus('a', 0)]);
      service.setLine(null);
      await flush();
      expect(hub().calls).toEqual([`JoinTenantLine ${LINE}`, `LeaveTenantLine ${LINE}`]);
      expect(ids()).toEqual([]);
    });

    it('con dos cambios seguidos y llamadas pendientes termina unido solo a la última', async () => {
      const THIRD_LINE = 'linea-300';
      await startWith([snapshotBus('a', 0)]);
      let releaseJoin!: () => void;
      hub().joinGate = new Promise((resolve) => (releaseJoin = resolve));

      service.setLine(OTHER_LINE);
      await flush();
      service.setLine(THIRD_LINE);
      await flush();
      hub().joinGate = null;
      releaseJoin();
      await flush();

      const joined = new Set<string>();
      for (const call of hub().calls) {
        const [method, lineId] = call.split(' ');
        if (method === 'JoinTenantLine') {
          joined.add(lineId);
        } else if (method === 'LeaveTenantLine') {
          joined.delete(lineId);
        }
      }
      expect([...joined]).toEqual([THIRD_LINE]);
      expect(hub().calls.at(-1)).toBe(`JoinTenantLine ${THIRD_LINE}`);
      const pending = liveRequests().filter((request) => !request.cancelled);
      expect(pending.map((request) => request.request.params.get('lineId'))).toEqual([THIRD_LINE]);
      pending[0].flush([]);
    });

    it('si la línea cambia mientras se une, termina unido a la última', async () => {
      service.setLine(LINE);
      service.start();
      let releaseJoin!: () => void;
      hub().joinGate = new Promise((resolve) => (releaseJoin = resolve));
      await flush();
      liveRequests()[0].flush([]);

      service.setLine(OTHER_LINE);
      hub().joinGate = null;
      releaseJoin();
      await flush();

      expect(hub().calls.at(-1)).toBe(`JoinTenantLine ${OTHER_LINE}`);
      expect(hub().calls).toContain(`LeaveTenantLine ${LINE}`);
      liveRequests()[0].flush([]);
    });

    it('al reconectar vuelve a unirse a la línea actual', async () => {
      await startWith([snapshotBus('a', 0)]);
      service.setLine(OTHER_LINE);
      await flush();
      liveRequests()[0].flush([]);

      hub().simulateReconnect();
      await flush();

      expect(hub().calls.at(-1)).toBe(`JoinTenantLine ${OTHER_LINE}`);
      expect(service.hubStatus()).toBe('connected');
      liveRequests()[0].flush([]);
    });

    it('al renovar la sesión el hub nuevo se une a la línea actual', async () => {
      await startWith([snapshotBus('a', 0)]);
      service.setLine(OTHER_LINE);
      await flush();
      liveRequests()[0].flush([]);
      const old = hub();

      renewed.next(new Date(NOW + 15 * 60_000));
      await flush();

      expect(hub()).not.toBe(old);
      expect(hub().calls).toEqual([`JoinTenantLine ${OTHER_LINE}`]);
      expect(old.stopCalls).toBe(1);
    });

    it('si la línea ya no es de la central avisa, no reintenta y se recupera al elegir otra', async () => {
      service.setLine(LINE);
      service.start();
      hub().missingLines.add(LINE);
      await flush();
      liveRequests()[0].flush([]);

      expect(service.lineUnavailable()).toBe(true);
      expect(service.hubStatus()).toBe('connected');
      await vi.advanceTimersByTimeAsync(60_000);
      expect(hubs).toHaveLength(1);
      expect(hub().stopCalls).toBe(0);

      service.setLine(OTHER_LINE);
      expect(service.lineUnavailable()).toBe(false);
      await flush();
      expect(hub().calls.at(-1)).toBe(`JoinTenantLine ${OTHER_LINE}`);
      expect(hub().calls).not.toContain(`LeaveTenantLine ${LINE}`);
      liveRequests()[0].flush([]);
    });
  });
});
