import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Dialog } from '@angular/cdk/dialog';
import { computed, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { AlertResponse } from '../../api/models/alert-response';
import { provideApiClient } from '../../core/api/provide-api-client';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { SessionStore } from '../../core/auth/session.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { MAP_ADAPTER_FACTORY } from '../../shared/map/map-adapter';
import { FakeMapAdapter } from '../../testing/fake-map-adapter';
import {
  alertResponse,
  fakeLineSelection,
  findButton,
  LINE_105,
  todayReport,
} from '../../testing/panel-testing';
import { ALERT_SOUND, ALERT_SOUND_STORAGE_KEY } from '../alerts/alert-sound';
import { OpenAlertsFeed, OpenAlertsStatus } from '../alerts/open-alerts-feed';
import { TodayTripsFeed, TodayTripsStatus } from '../../core/reports/today-trips-feed';
import { TodayReportResponse } from '../../api/models/today-report-response';
import { BusTripsTodayResponse } from '../../api/models/bus-trips-today-response';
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

class FakeAlertsFeed {
  readonly alerts = signal<AlertResponse[]>([]);
  readonly status = signal<OpenAlertsStatus>('ready');
  readonly opened = new Subject<AlertResponse[]>();
  readonly watched: (string | null)[] = [];
  readonly keepPolling: boolean[] = [];
  refreshed = 0;
  readonly byBus = computed(() => {
    const result = new Map<string, AlertResponse[]>();
    for (const alert of this.alerts()) {
      result.set(alert.busId, [...(result.get(alert.busId) ?? []), alert]);
    }
    return result;
  });

  watch(lineId: string | null): void {
    this.watched.push(lineId);
  }
  stop(): void {
    this.watched.push(null);
  }
  refresh(): void {
    this.refreshed += 1;
  }
  keepPollingWhenHidden(keep: boolean): void {
    this.keepPolling.push(keep);
  }
  replace(alert: AlertResponse): void {
    this.alerts.update((items) => items.map((item) => (item.id === alert.id ? alert : item)));
  }
}

class FakeTodayTrips {
  readonly report = signal<TodayReportResponse | null>(null);
  readonly status = signal<TodayTripsStatus>('loading');
  readonly watched: (string | null)[] = [];
  readonly byBus = computed(
    () =>
      new Map<string, BusTripsTodayResponse>(
        (this.report()?.byBus ?? []).map((item) => [item.busId, item]),
      ),
  );

  watch(lineId: string | null): void {
    this.watched.push(lineId);
  }
  stop(): void {
    this.watched.push(null);
  }
}

describe('MonitoringPage', () => {
  let live: FakeLive;
  let alertsFeed: FakeAlertsFeed;
  let todayTrips: FakeTodayTrips;
  let sound: { play: ReturnType<typeof vi.fn> };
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
    alertsFeed = new FakeAlertsFeed();
    todayTrips = new FakeTodayTrips();
    sound = { play: vi.fn().mockResolvedValue(true) };
    adapter = new FakeMapAdapter();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ALERT_SOUND, useValue: sound },
        provideHttpClient(),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
        { provide: MAP_ADAPTER_FACTORY, useValue: () => Promise.resolve(adapter) },
        { provide: SessionStore, useValue: { role: signal('TenantAdmin') } },
        { provide: LineSelectionStore, useValue: fakeLineSelection(LINE_105) },
      ],
    });
    TestBed.overrideComponent(MonitoringPage, {
      set: {
        providers: [
          { provide: TenantLiveService, useValue: live },
          { provide: OpenAlertsFeed, useValue: alertsFeed },
          { provide: TodayTripsFeed, useValue: todayTrips },
        ],
      },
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

  it('muestra las vueltas de hoy de la línea seguida, con las incompletas y las pendientes', async () => {
    expect(todayTrips.watched).toEqual(['linea-105']);
    const card = () =>
      [
        ...[
          ...(fixture.nativeElement as HTMLElement).querySelectorAll(
            '[aria-label="Indicadores"] > div',
          ),
        ][5].children,
      ]
        .map((part) => part.textContent?.replace(/\s+/g, ' ').trim())
        .join(' ');
    expect(card()).toBe('Vueltas hoy Cargando…');

    todayTrips.report.set(todayReport());
    todayTrips.status.set('ready');
    await settle();
    expect(card()).toBe('Vueltas hoy 57 completas 2 incompletas · 14 en curso o por medir');

    todayTrips.report.set(todayReport({ incompleteTrips: 0, pendingTrips: 0 }));
    await settle();
    expect(card()).toBe('Vueltas hoy 57 completas');

    const buttons = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')];
    buttons.find((button) => button.textContent?.trim() === 'Ida')!.click();
    await settle();
    expect(card()).toBe('Vueltas hoy 57 completas ambos sentidos');
    buttons.find((button) => button.textContent?.trim() === 'Ida y vuelta')!.click();
    await settle();

    todayTrips.report.set(null);
    todayTrips.status.set('error');
    await settle();
    expect(card()).toBe('Vueltas hoy No se pudieron cargar. Se reintentará en un minuto.');
  });

  it('el detalle del bus dice sus vueltas de hoy', async () => {
    const trackRequest = (busId: string) =>
      http
        .expectOne((r) => r.url === `${API}/admin/shifts/turno-${busId}/track`)
        .flush({
          shiftId: `turno-${busId}`,
          tripId: null,
          from: '',
          to: '',
          pointCount: 0,
          geometry: null,
        });
    const details = () => {
      const term = [
        ...(fixture.nativeElement as HTMLElement).querySelectorAll('app-bus-details dt'),
      ].find((dt) => dt.textContent?.trim() === 'Vueltas hoy');
      return term?.nextElementSibling?.textContent?.trim();
    };

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('#bus-12')!.click();
    await settle();
    trackRequest('12');
    await settle();
    expect(details()).toBe('Cargando…');

    todayTrips.report.set(
      todayReport({
        byBus: [{ busId: '12', completedTrips: 4, incompleteTrips: 1, pendingTrips: 1 }],
      }),
    );
    todayTrips.status.set('ready');
    await settle();
    expect(details()).toBe('4 completas · 1 incompleta · 1 en curso o por medir');

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('#bus-33')!.click();
    await settle();
    trackRequest('33');
    await settle();
    expect(details()).toBe('0 completas');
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

  describe('alertas de la línea', () => {
    const offRoute = () =>
      alertResponse({ id: 'alerta-27', busId: '27', internalNumber: '27', peakOffRouteM: 1150 });
    const stopped = () =>
      alertResponse({
        id: 'alerta-12',
        type: 'Stopped',
        busId: '12',
        internalNumber: '12',
        startedAt: new Date(NOW - 14 * 60_000).toISOString(),
        peakOffRouteM: null,
        landmarkName: 'Plaza 14 de Septiembre',
        acknowledgedAt: new Date(NOW - 60_000).toISOString(),
        acknowledgedByName: 'Ana Rojas',
      });

    beforeEach(() => localStorage.removeItem(ALERT_SOUND_STORAGE_KEY));
    afterEach(() => {
      localStorage.removeItem(ALERT_SOUND_STORAGE_KEY);
      TestBed.inject(Dialog).closeAll();
    });

    it('sigue las alertas de la línea elegida', () => {
      expect(alertsFeed.watched).toEqual(['linea-105']);
    });

    it('muestra el indicador, la tarjeta y el marcador "Con alerta" con prioridad', async () => {
      alertsFeed.alerts.set([offRoute(), stopped()]);
      await settle();

      const cards = [
        ...(fixture.nativeElement as HTMLElement).querySelectorAll(
          '[aria-label="Indicadores"] > div',
        ),
      ].map((card) => card.textContent?.replace(/\s+/g, ' ').trim());
      expect(cards[2]).toMatch(/^Fuera de ruta ?1$/);
      expect(cards[4]).toMatch(/^Alertas activas ?2 1 sin atender$/);

      const card = (fixture.nativeElement as HTMLElement).querySelector(
        '[aria-labelledby="alertas-linea"]',
      )!;
      const cardText = card.textContent?.replace(/\s+/g, ' ') ?? '';
      expect(cardText).toContain('Int. 27 fuera de ruta');
      expect(cardText).toContain('A 1,2 km del recorrido');
      expect(cardText).toContain('Int. 12 detenido 14 min');
      expect(cardText).toContain('Cerca de Plaza 14 de Septiembre');
      expect(cardText).toContain('Atendida por Ana Rojas');
      expect(text()).toContain('Con alerta');
      expect(text()).toContain('Ida · Con alerta: fuera de ruta');
      expect(text()).toContain('Ida · Con alerta: detenido');

      await new Promise((resolve) => setTimeout(resolve, 1100));
      const buses = adapter.sources.get('buses') as {
        features: { properties: { busId: string; status: string } }[];
      };
      const statusOf = (busId: string) =>
        buses.features.find((feature) => feature.properties.busId === busId)?.properties.status;
      expect(statusOf('27')).toBe('alert');
      expect(statusOf('12')).toBe('alert');
      expect(statusOf('08')).toBe('stale');
      expect(statusOf('33')).toBe('onRoute');

      const select = (fixture.nativeElement as HTMLElement).querySelector('select')!;
      select.value = 'alert';
      select.dispatchEvent(new Event('change'));
      await settle();
      expect(text()).toContain('Buses (2)');
    });

    it('sin alertas lo dice en la tarjeta', async () => {
      expect(text()).toContain('Sin alertas activas en esta línea.');
      alertsFeed.status.set('error');
      await settle();
      expect(text()).toContain('No se pudieron actualizar las alertas');
    });

    it('el detalle del bus muestra sus alertas', async () => {
      alertsFeed.alerts.set([offRoute()]);
      await settle();
      findButton('Ver en el mapa', fixture.nativeElement).click();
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
      const details = (fixture.nativeElement as HTMLElement).querySelector('app-bus-details')!;
      expect(details.textContent).toContain('Con alerta · Fuera de ruta');
      expect(details.textContent).toContain('Fuera de ruta desde las 09:54 (sin atender)');
    });

    it('avisa si el bus de la alerta no está en el mapa', async () => {
      alertsFeed.alerts.set([offRoute()]);
      live.set([...live.buses()].filter((item) => item.busId !== '27'));
      await settle();
      findButton('Ver en el mapa', fixture.nativeElement).click();
      await settle();
      expect(text()).toContain('El Int. 27 no aparece ahora en el mapa');
    });

    it('suena solo con el sonido activado, por alertas nuevas, y recuerda la preferencia', async () => {
      alertsFeed.opened.next([offRoute()]);
      expect(sound.play).not.toHaveBeenCalled();

      findButton('Sonido desactivado', fixture.nativeElement).click();
      await settle();
      expect(localStorage.getItem(ALERT_SOUND_STORAGE_KEY)).toBe('on');
      expect(sound.play).toHaveBeenCalledTimes(1);
      expect(
        findButton('Sonido activado', fixture.nativeElement).getAttribute('aria-pressed'),
      ).toBe('true');

      alertsFeed.opened.next([offRoute()]);
      expect(sound.play).toHaveBeenCalledTimes(2);

      findButton('Sonido activado', fixture.nativeElement).click();
      await settle();
      expect(localStorage.getItem(ALERT_SOUND_STORAGE_KEY)).toBe('off');
      alertsFeed.opened.next([offRoute()]);
      expect(sound.play).toHaveBeenCalledTimes(2);
    });

    it('atiende una alerta desde la tarjeta', async () => {
      alertsFeed.alerts.set([offRoute()]);
      await settle();
      (fixture.nativeElement as HTMLElement)
        .querySelector<HTMLButtonElement>('[aria-label="Atender la alerta del Int. 27"]')!
        .click();
      await settle();
      const dialog = document.querySelector<HTMLElement>('[role="dialog"]')!;
      findButton('Marcar como atendida', dialog).click();
      await settle();
      const request = http.expectOne(`${API}/admin/alerts/alerta-27/acknowledge`);
      expect(request.request.body).toEqual({ note: null });
      request.flush({
        ...offRoute(),
        acknowledgedAt: new Date(NOW).toISOString(),
        acknowledgedByName: 'Ana Rojas',
      });
      await settle();
      await settle();
      expect(alertsFeed.refreshed).toBe(1);
      expect(alertsFeed.alerts()[0].acknowledgedByName).toBe('Ana Rojas');
      const indicator = (fixture.nativeElement as HTMLElement).querySelector(
        '[aria-label="Indicadores"] > div:nth-child(5)',
      );
      expect(indicator?.textContent?.replace(/\s+/g, ' ').trim()).toMatch(/^Alertas activas ?1$/);
    });

    const flushTrack = (busId: string) =>
      http
        .expectOne((r) => r.url === `${API}/admin/shifts/turno-${busId}/track`)
        .flush({
          shiftId: `turno-${busId}`,
          tripId: null,
          from: '',
          to: '',
          pointCount: 0,
          geometry: null,
        });
    const detailsText = () =>
      (fixture.nativeElement as HTMLElement).querySelector('app-bus-details')?.textContent ?? '';

    it('con ?linea y ?bus cambia la línea del selector y abre el bus', async () => {
      const lines = TestBed.inject(LineSelectionStore);
      const select = vi.spyOn(lines, 'select');
      fixture.componentRef.setInput('linea', 'linea-210');
      fixture.componentRef.setInput('bus', '27');
      await settle();
      expect(select).toHaveBeenCalledWith('linea-210');
      expect(live.lines).toEqual(['linea-105', 'linea-210']);
      expect(alertsFeed.watched).toEqual(['linea-105', 'linea-210']);
      http.expectOne(`${API}/public/lines/linea-210`).flush({
        id: 'linea-210',
        code: '210',
        name: 'Cooperativa Norte',
        color: '#0E6B55',
        centralName: 'Central',
        fares: { current: null, scheduled: null },
        routes: [],
      });
      flushTrack('27');
      await settle();
      expect(detailsText()).toContain('Int. 27');
    });

    it('con una ?linea que no existe no abre el bus de la línea actual', async () => {
      fixture.componentRef.setInput('linea', 'linea-999');
      fixture.componentRef.setInput('bus', '27');
      await settle();
      expect(live.lines).toEqual(['linea-105']);
      expect((fixture.nativeElement as HTMLElement).querySelector('app-bus-details')).toBeNull();
      expect(text()).not.toContain('no aparece ahora en el mapa');
    });

    it('con ?bus espera la foto viva y avisa si el bus no está', async () => {
      live.snapshotStatus.set('loading');
      fixture.componentRef.setInput('bus', '50');
      await settle();
      expect(text()).not.toContain('no aparece ahora en el mapa');

      live.set([...live.buses(), bus('50')]);
      await settle();
      flushTrack('50');
      await settle();
      expect(detailsText()).toContain('Int. 50');

      fixture.componentRef.setInput('bus', '77');
      await settle();
      expect(text()).not.toContain('no aparece ahora en el mapa');
      live.snapshotStatus.set('ready');
      await settle();
      expect(text()).toContain(
        'El bus de la alerta no aparece ahora en el mapa: puede estar sin señal o fuera de servicio.',
      );
    });

    it('con ?bus abre también un bus estacionado', async () => {
      live.park('27');
      fixture.componentRef.setInput('bus', '27');
      await settle();
      flushTrack('27');
      await settle();
      expect(detailsText()).toContain('Int. 27');
    });

    it('con el sonido activado el feed sigue consultando con la pestaña oculta', async () => {
      expect(alertsFeed.keepPolling.at(-1)).toBe(false);
      findButton('Sonido desactivado', fixture.nativeElement).click();
      await settle();
      expect(alertsFeed.keepPolling.at(-1)).toBe(true);
      findButton('Sonido activado', fixture.nativeElement).click();
      await settle();
      expect(alertsFeed.keepPolling.at(-1)).toBe(false);
    });

    it('si el navegador bloquea el sonido pide tocar la pantalla', async () => {
      sound.play.mockResolvedValue(false);
      findButton('Sonido desactivado', fixture.nativeElement).click();
      await settle();
      expect(text()).toContain('Toque la pantalla para habilitar el sonido.');

      document.dispatchEvent(new Event('pointerdown'));
      await settle();
      expect(text()).not.toContain('Toque la pantalla');

      alertsFeed.opened.next([offRoute()]);
      await settle();
      expect(text()).toContain('Toque la pantalla para habilitar el sonido.');

      sound.play.mockResolvedValue(true);
      alertsFeed.opened.next([offRoute()]);
      await settle();
      expect(text()).not.toContain('Toque la pantalla');
    });

    it('tras atender o cancelar deja el foco en un control que sigue existiendo', async () => {
      alertsFeed.alerts.set([offRoute()]);
      await settle();
      const attend = () =>
        (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
          '[aria-label="Atender la alerta del Int. 27"]',
        );

      attend()!.click();
      await settle();
      findButton('Cancelar', document.querySelector<HTMLElement>('[role="dialog"]')!).click();
      await settle();
      await settle();
      expect(document.activeElement).toBe(attend());

      attend()!.click();
      await settle();
      findButton(
        'Marcar como atendida',
        document.querySelector<HTMLElement>('[role="dialog"]')!,
      ).click();
      await settle();
      http.expectOne(`${API}/admin/alerts/alerta-27/acknowledge`).flush({
        ...offRoute(),
        acknowledgedAt: new Date(NOW).toISOString(),
        acknowledgedByName: 'Ana Rojas',
      });
      await settle();
      await settle();
      expect(attend()).toBeNull();
      expect(document.activeElement?.getAttribute('aria-label')).toBe('Ver en el mapa el Int. 27');
    });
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
      set: {
        providers: [
          { provide: TenantLiveService, useValue: new FakeLive() },
          { provide: OpenAlertsFeed, useValue: new FakeAlertsFeed() },
          { provide: TodayTripsFeed, useValue: new FakeTodayTrips() },
        ],
      },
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
