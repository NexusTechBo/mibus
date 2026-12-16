import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { computed, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideApiClient } from '../../core/api/provide-api-client';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { SessionStore } from '../../core/auth/session.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { MAP_ADAPTER_FACTORY } from '../../shared/map/map-adapter';
import { FakeMapAdapter } from '../../testing/fake-map-adapter';
import { LiveBus } from './live-bus';
import { MonitoringPage } from './monitoring-page';
import { HubStatus, SnapshotStatus, TenantLiveService } from './tenant-live.service';

const API = 'http://api.test';
const NOW = Date.parse('2026-12-15T14:00:00Z');

function bus(busId: string, overrides: Partial<LiveBus> = {}): LiveBus {
  return {
    busId,
    lineId: 'linea-105',
    direction: 'Outbound',
    lat: -17.39,
    lng: -66.15,
    speedKmh: 20,
    heading: null,
    recordedAt: new Date(NOW).toISOString(),
    recordedAtMs: NOW,
    internalNumber: busId,
    plate: `P-${busId}`,
    progressM: 1000,
    routeLengthM: 4000,
    avgSpeedKmh: 18,
    occupancy: 'Seats',
    offRoute: false,
    offRouteM: null,
    shiftId: `turno-${busId}`,
    tripSequence: 2,
    driverName: `Chofer ${busId}`,
    updatedAt: NOW,
    ...overrides,
  };
}

class FakeLive {
  readonly busesById = signal(new Map<string, LiveBus>());
  readonly parkedById = signal(new Map<string, LiveBus>());
  readonly buses = computed(() => [...this.busesById().values()]);
  readonly hubStatus = signal<HubStatus>('connected');
  readonly snapshotStatus = signal<SnapshotStatus>('ready');
  readonly now = signal(NOW);
  readonly clockOffsetMs = signal(0);
  readonly lastUpdateAt = signal<number | null>(NOW - 4000);
  readonly lineUnavailable = signal(false);
  readonly lines: (string | null)[] = [];
  started = false;

  start(): void {
    this.started = true;
  }
  setLine(lineId: string | null): void {
    this.lines.push(lineId);
  }
  bus(busId: string | null): LiveBus | null {
    return busId ? (this.busesById().get(busId) ?? null) : null;
  }
  parkedBus(busId: string | null): LiveBus | null {
    return busId ? (this.parkedById().get(busId) ?? null) : null;
  }
  park(busId: string): void {
    const parked = this.busesById().get(busId)!;
    this.set([...this.busesById().values()].filter((item) => item.busId !== busId));
    this.parkedById.set(new Map([[busId, parked]]));
  }
  set(buses: LiveBus[]): void {
    this.busesById.set(new Map(buses.map((item) => [item.busId, item])));
  }
}

describe('MonitoringPage', () => {
  let live: FakeLive;
  let adapter: FakeMapAdapter;
  let http: HttpTestingController;
  let fixture: ComponentFixture<MonitoringPage>;

  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';
  const settle = async () => {
    for (let i = 0; i < 3; i++) {
      await Promise.resolve();
      TestBed.tick();
    }
  };

  beforeEach(async () => {
    live = new FakeLive();
    adapter = new FakeMapAdapter();
    const line = { id: 'linea-105', code: '105', name: 'Sindicato Central' };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
        { provide: MAP_ADAPTER_FACTORY, useValue: () => Promise.resolve(adapter) },
        { provide: SessionStore, useValue: { role: signal('TenantAdmin') } },
        {
          provide: LineSelectionStore,
          useValue: {
            lines: signal([line]),
            isLoading: signal(false),
            hasError: signal(false),
            selectedLineId: signal(line.id),
            selectedLine: signal(line),
            reload: () => undefined,
          },
        },
      ],
    });
    TestBed.overrideComponent(MonitoringPage, {
      set: { providers: [{ provide: TenantLiveService, useValue: live }] },
    });
    http = TestBed.inject(HttpTestingController);
    live.set([
      bus('12'),
      bus('27', { offRoute: true, offRouteM: 1100, progressM: null }),
      bus('08', { recordedAtMs: NOW - 120_000, speedKmh: 0 }),
      bus('33', { direction: 'Inbound' }),
    ]);
    fixture = TestBed.createComponent(MonitoringPage);
    await settle();
    http.expectOne(`${API}/public/lines/linea-105`).flush({
      id: 'linea-105',
      code: '105',
      name: 'Sindicato Central',
      color: '#0E6B55',
      centralName: 'Central',
      fares: { current: null, scheduled: null },
      routes: [
        {
          id: 'ruta-ida',
          direction: 'Outbound',
          fromName: 'Terminal',
          toName: 'Quillacollo',
          lengthM: 4000,
          version: 1,
          landmarks: [],
          geometry: {
            type: 'LineString',
            coordinates: [
              [-66.2, -17.4],
              [-66.1, -17.35],
            ],
          },
        },
      ],
    });
    await settle();
  });

  afterEach(() => http.verify());

  it('arranca el tiempo real con la línea elegida y dibuja la ruta y los buses', () => {
    expect(live.started).toBe(true);
    expect(live.lines).toEqual(['linea-105']);
    expect(text()).toContain('Línea 105 · Sindicato Central');
    expect(text()).toContain('actualizado hace 4 s');
    expect(adapter.layers).toContain('buses');
    expect(adapter.fitted).toHaveLength(1);
  });

  it('muestra los indicadores del estado vivo', () => {
    const cards = [
      ...(fixture.nativeElement as HTMLElement).querySelectorAll(
        '[aria-label="Indicadores"] > div',
      ),
    ].map((card) => card.textContent?.replace(/\s+/g, ' ').trim());
    expect(cards[0]).toBe('Buses en ruta 2 de 4');
    expect(cards[2]).toMatch(/^Fuera de ruta ?1$/);
    expect(cards[3]).toMatch(/^Sin actualizar ?1$/);
    expect(text()).toContain('Ida · hacia Quillacollo');
    expect(text()).toContain('Se necesitan al menos 3 buses en ruta');
  });

  it('filtra por sentido y por estado', async () => {
    const buttons = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')];
    buttons.find((button) => button.textContent?.trim() === 'Vuelta')!.click();
    await settle();
    expect(text()).toContain('Buses (1)');

    buttons.find((button) => button.textContent?.trim() === 'Ida y vuelta')!.click();
    const select = (fixture.nativeElement as HTMLElement).querySelector('select')!;
    select.value = 'offRoute';
    select.dispatchEvent(new Event('change'));
    await settle();
    expect(text()).toContain('Buses (1)');
    expect(text()).toContain('Fuera de ruta, a 1,1 km');
  });

  it('al elegir un bus muestra su detalle y pide el rastro de la última hora', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    try {
      (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('#bus-12')!.click();
      await settle();

      const request = http.expectOne((r) => r.url === `${API}/admin/shifts/turno-12/track`);
      expect(request.request.params.get('since')).toBe(new Date(NOW - 3_600_000).toISOString());
      expect(request.request.params.has('simplifyM')).toBe(false);
      request.flush({
        shiftId: 'turno-12',
        tripId: null,
        from: new Date(NOW - 3_600_000).toISOString(),
        to: new Date(NOW).toISOString(),
        pointCount: 40,
        geometry: {
          type: 'LineString',
          coordinates: [
            [-66.2, -17.4],
            [-66.19, -17.39],
          ],
        },
      });
      await settle();
    } finally {
      vi.useRealTimers();
    }

    const details = (fixture.nativeElement as HTMLElement).querySelector('app-bus-details')!;
    expect(details.textContent).toContain('Int. 12');
    expect(details.textContent).toContain('Chofer 12');
    expect(details.textContent).toContain('Con asientos');
    expect(details.textContent).toContain('25 % · 1 km de 4 km');
    expect(details.textContent).toContain('Ida hacia Quillacollo · vuelta 2');
    expect(details.textContent).toContain('Rastro de la última hora en el mapa');
    const track = adapter.sources.get('track') as { features: unknown[] };
    expect(track.features).toHaveLength(1);

    adapter.click('buses', { busId: '27' });
    await settle();
    http
      .expectOne((r) => r.url === `${API}/admin/shifts/turno-27/track`)
      .flush({
        shiftId: 'turno-27',
        tripId: null,
        from: '',
        to: '',
        pointCount: 0,
        geometry: null,
      });
    await settle();
    expect(details.textContent).toContain('Sí, a 1,1 km del recorrido');
    expect(details.textContent).toContain('Sin recorrido grabado en la última hora');
  });

  it('avisa cuando la ubicación en vivo no está disponible o se está reconectando', async () => {
    live.snapshotStatus.set('unavailable');
    live.hubStatus.set('reconnecting');
    await settle();

    expect(text()).toContain('Ubicación en vivo no disponible');
    expect(text()).toContain('Reconectando con el servidor');
  });

  it('avisa si la línea elegida ya no está disponible y permite actualizar las líneas', async () => {
    live.lineUnavailable.set(true);
    await settle();

    expect(text()).toContain('La línea elegida ya no está disponible');
    const reload = vi.spyOn(TestBed.inject(LineSelectionStore), 'reload');
    [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')]
      .find((button) => button.textContent?.trim() === 'Actualizar líneas')!
      .click();
    expect(reload).toHaveBeenCalled();
  });

  describe('detalle del bus y foco', () => {
    const root = () => fixture.nativeElement as HTMLElement;
    const flushTracks = () =>
      http
        .match((r) => r.url.includes('/admin/shifts/'))
        .forEach((request) =>
          request.flush({
            shiftId: 'turno-12',
            tripId: null,
            from: '',
            to: '',
            pointCount: 0,
            geometry: null,
          }),
        );
    const escape = () =>
      document.body.dispatchEvent(
        new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }),
      );

    beforeEach(() => document.body.appendChild(root()));
    afterEach(() => root().remove());

    async function selectBus12() {
      root().querySelector<HTMLButtonElement>('#bus-12')!.click();
      await settle();
      flushTracks();
      await settle();
    }

    it('enfoca el encabezado al elegir un bus y no al recrear el detalle', async () => {
      await selectBus12();
      expect(document.activeElement?.tagName).toBe('H2');

      const bus12 = live.bus('12')!;
      live.set([...live.buses()].filter((item) => item.busId !== '12'));
      await settle();
      expect(text()).toContain('El bus seleccionado ya no está en servicio.');
      root().querySelector<HTMLButtonElement>('#bus-27')!.focus();

      live.set([...live.buses(), bus12]);
      await settle();
      flushTracks();
      await settle();
      expect(root().querySelector('app-bus-details')).not.toBeNull();
      expect(document.activeElement?.id).toBe('bus-27');
    });

    it('mientras el bus cambia de sentido mantiene el detalle con sus datos', async () => {
      await selectBus12();
      live.park('12');
      await settle();
      flushTracks();
      await settle();

      const details = root().querySelector('app-bus-details')!;
      expect(details.textContent).toContain('Cambiando de sentido…');
      expect(details.textContent).toContain('Chofer 12');
      expect(text()).not.toContain('ya no está en servicio');
    });

    it('Escape ya atendido por otro control no cierra el detalle ni la pantalla completa', async () => {
      await selectBus12();
      expect(root().querySelector('app-bus-details')).not.toBeNull();
      const consume = (event: Event) => event.preventDefault();
      document.body.addEventListener('keydown', consume);
      escape();
      await settle();
      document.body.removeEventListener('keydown', consume);
      expect(root().querySelector('app-bus-details')).not.toBeNull();

      escape();
      await settle();
      expect(root().querySelector('app-bus-details')).toBeNull();
      expect(document.activeElement?.id).toBe('bus-12');
    });
  });
});

describe('MonitoringPage sin líneas', () => {
  async function render(role: 'TenantAdmin' | 'TenantOperator') {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
        { provide: MAP_ADAPTER_FACTORY, useValue: () => Promise.resolve(new FakeMapAdapter()) },
        { provide: SessionStore, useValue: { role: signal(role) } },
        {
          provide: LineSelectionStore,
          useValue: {
            lines: signal([]),
            isLoading: signal(false),
            hasError: signal(false),
            selectedLineId: signal(null),
            selectedLine: signal(null),
            reload: () => undefined,
          },
        },
      ],
    });
    TestBed.overrideComponent(MonitoringPage, {
      set: { providers: [{ provide: TenantLiveService, useValue: new FakeLive() }] },
    });
    const fixture = TestBed.createComponent(MonitoringPage);
    for (let i = 0; i < 3; i++) {
      await Promise.resolve();
      TestBed.tick();
    }
    TestBed.inject(HttpTestingController).verify();
    return fixture.nativeElement as HTMLElement;
  }

  it('guía al administrador a los primeros pasos', async () => {
    const element = await render('TenantAdmin');
    expect(element.textContent).toContain('La central aún no tiene líneas');
    const link = element.querySelector<HTMLAnchorElement>(
      'a[href="/configuracion/primeros-pasos"]',
    );
    expect(link?.textContent?.trim()).toBe('Ir a primeros pasos');
  });

  it('al operador le explica que las registra el administrador', async () => {
    const element = await render('TenantOperator');
    expect(element.textContent).toContain('El administrador de la central registra las líneas.');
    expect(element.querySelector('a[href="/configuracion/primeros-pasos"]')).toBeNull();
  });
});
