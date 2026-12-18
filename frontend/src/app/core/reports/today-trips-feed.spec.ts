import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { providePanelTesting, TEST_API, todayReport } from '../../testing/panel-testing';
import {
  TODAY_TRIPS_POLL_MS,
  TodayTripsFeed,
  todayTripsExtras,
  todayTripsText,
} from './today-trips-feed';

describe('TodayTripsFeed', () => {
  let http: HttpTestingController;
  let feed: TodayTripsFeed;
  let hidden: boolean;

  const expectToday = () =>
    http.expectOne((request) => request.url === `${TEST_API}/admin/reports/today`);
  const setHidden = (value: boolean) => {
    hidden = value;
    document.dispatchEvent(new Event('visibilitychange'));
  };

  beforeEach(() => {
    vi.useFakeTimers();
    hidden = false;
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => hidden });
    TestBed.configureTestingModule({ providers: [...providePanelTesting(), TodayTripsFeed] });
    http = TestBed.inject(HttpTestingController);
    feed = TestBed.inject(TodayTripsFeed);
  });

  afterEach(() => {
    feed.stop();
    http.verify();
    vi.useRealTimers();
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => false });
  });

  it('pide las vueltas de hoy de la línea y las vuelve a consultar cada 60 s con ETag', () => {
    feed.watch('linea-105');
    expect(feed.status()).toBe('loading');
    const first = expectToday();
    expect(first.request.params.get('lineId')).toBe('linea-105');
    expect(first.request.headers.has('If-None-Match')).toBe(false);
    first.flush(todayReport(), { headers: { ETag: 'W/"h1"' } });
    expect(feed.status()).toBe('ready');
    expect(feed.report()?.completedTrips).toBe(57);
    expect(feed.byBus().get('bus-12')?.completedTrips).toBe(4);

    vi.advanceTimersByTime(TODAY_TRIPS_POLL_MS - 1);
    http.expectNone(`${TEST_API}/admin/reports/today`);
    vi.advanceTimersByTime(1);
    const second = expectToday();
    expect(second.request.headers.get('If-None-Match')).toBe('W/"h1"');
    second.flush(null, { status: 304, statusText: 'Not Modified' });
    expect(feed.report()?.completedTrips).toBe(57);
    expect(feed.status()).toBe('ready');
  });

  it('se pausa con la pestaña oculta y consulta enseguida al volver', () => {
    feed.watch('linea-105');
    expectToday().flush(todayReport());
    setHidden(true);
    vi.advanceTimersByTime(TODAY_TRIPS_POLL_MS * 3);
    http.expectNone(`${TEST_API}/admin/reports/today`);
    setHidden(false);
    expectToday().flush(todayReport({ completedTrips: 60 }));
    expect(feed.report()?.completedTrips).toBe(60);
  });

  it('al cambiar de línea descarta lo anterior y no reenvía el ETag', () => {
    feed.watch('linea-105');
    expectToday().flush(todayReport(), { headers: { ETag: 'W/"h1"' } });
    feed.watch('linea-210');
    expect(feed.report()).toBeNull();
    const request = expectToday();
    expect(request.request.params.get('lineId')).toBe('linea-210');
    expect(request.request.headers.has('If-None-Match')).toBe(false);
    request.flush(todayReport({ completedTrips: 3, byBus: [] }));
    expect(feed.byBus().size).toBe(0);
    feed.watch('linea-210');
    http.expectNone(`${TEST_API}/admin/reports/today`);
  });

  it('marca el error, conserva lo último y reintenta en el siguiente intervalo', () => {
    feed.watch('linea-105');
    expectToday().flush(todayReport());
    vi.advanceTimersByTime(TODAY_TRIPS_POLL_MS);
    expectToday().flush(null, { status: 500, statusText: 'Error' });
    expect(feed.status()).toBe('error');
    expect(feed.report()?.completedTrips).toBe(57);
    vi.advanceTimersByTime(TODAY_TRIPS_POLL_MS);
    expectToday().flush(todayReport({ completedTrips: 58 }));
    expect(feed.status()).toBe('ready');
  });

  it('stop deja de consultar', () => {
    feed.watch('linea-105');
    expectToday().flush(todayReport());
    feed.stop();
    expect(feed.status()).toBe('idle');
    expect(feed.report()).toBeNull();
    vi.advanceTimersByTime(TODAY_TRIPS_POLL_MS * 2);
    http.expectNone(`${TEST_API}/admin/reports/today`);
  });

  it('describe las vueltas de un bus', () => {
    expect(todayTripsText(undefined)).toBe('0 completas');
    expect(todayTripsText({ completedTrips: 1, incompleteTrips: 0, pendingTrips: 0 })).toBe(
      '1 completa',
    );
    expect(todayTripsText({ completedTrips: 4, incompleteTrips: 1, pendingTrips: 2 })).toBe(
      '4 completas · 1 incompleta · 2 en curso o por medir',
    );
    expect(todayTripsText({ completedTrips: 1200, incompleteTrips: 0, pendingTrips: 1500 })).toBe(
      '1.200 completas · 1.500 en curso o por medir',
    );
    expect(todayTripsExtras({ completedTrips: 3, incompleteTrips: 2, pendingTrips: 0 })).toBe(
      '2 incompletas',
    );
    expect(todayTripsExtras(null)).toBe('');
  });
});
