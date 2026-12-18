import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AlertResponse } from '../../api/models/alert-response';
import { alertResponse, page, providePanelTesting, TEST_API } from '../../testing/panel-testing';
import { OPEN_ALERTS_POLL_MS, OpenAlertsFeed } from './open-alerts-feed';

describe('OpenAlertsFeed', () => {
  let http: HttpTestingController;
  let feed: OpenAlertsFeed;
  let opened: AlertResponse[][];

  const expectList = () => http.expectOne((request) => request.url === `${TEST_API}/admin/alerts`);

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [...providePanelTesting(), OpenAlertsFeed] });
    http = TestBed.inject(HttpTestingController);
    feed = TestBed.inject(OpenAlertsFeed);
    opened = [];
    feed.opened.subscribe((alerts) => opened.push(alerts));
  });

  afterEach(() => {
    feed.stop();
    http.verify();
    vi.useRealTimers();
  });

  it('pide las abiertas de la línea, de a 100, y las consulta cada 15 s con ETag', () => {
    feed.watch('linea-105');
    expect(feed.status()).toBe('loading');
    const first = expectList();
    expect(first.request.params.get('status')).toBe('Open');
    expect(first.request.params.get('lineId')).toBe('linea-105');
    expect(first.request.params.get('pageSize')).toBe('100');
    first.flush(page([alertResponse()]), { headers: { ETag: 'W/"a"' } });
    expect(feed.status()).toBe('ready');
    expect(feed.alerts()).toHaveLength(1);
    expect(feed.byBus().get('bus-27')).toHaveLength(1);

    vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS);
    const second = expectList();
    expect(second.request.headers.get('If-None-Match')).toBe('W/"a"');
    second.flush(null, { status: 304, statusText: 'Not Modified' });
    expect(feed.alerts()).toHaveLength(1);
    expect(feed.status()).toBe('ready');
  });

  it('sin línea pide las de toda la central', () => {
    feed.watch(null);
    const request = expectList();
    expect(request.request.params.has('lineId')).toBe(false);
    request.flush(page([]));
  });

  it('avisa solo las alertas nuevas, no las de la primera carga', () => {
    feed.watch('linea-105');
    expectList().flush(page([alertResponse()]));
    expect(opened).toEqual([]);

    vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS);
    const nueva = alertResponse({ id: 'alerta-2', busId: 'bus-12', internalNumber: '12' });
    expectList().flush(page([nueva, alertResponse()]));
    expect(opened).toEqual([[nueva]]);

    vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS);
    expectList().flush(page([nueva]));
    expect(opened).toHaveLength(1);
  });

  it('al cambiar de línea empieza de cero y no avisa lo que ya estaba abierto', () => {
    feed.watch('linea-105');
    expectList().flush(page([alertResponse()]), { headers: { ETag: 'W/"a"' } });

    feed.watch('linea-210');
    expect(feed.alerts()).toEqual([]);
    const request = expectList();
    expect(request.request.params.get('lineId')).toBe('linea-210');
    expect(request.request.headers.has('If-None-Match')).toBe(false);
    request.flush(page([alertResponse({ id: 'alerta-9', lineId: 'linea-210' })]));
    expect(opened).toEqual([]);
  });

  it('marca el error y sigue intentando', () => {
    feed.watch('linea-105');
    expectList().flush(null, { status: 500, statusText: 'Error' });
    expect(feed.status()).toBe('error');
    vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS);
    expectList().flush(page([]));
    expect(feed.status()).toBe('ready');
  });

  it('reemplaza una alerta atendida y refresca enseguida', () => {
    feed.watch('linea-105');
    expectList().flush(page([alertResponse()]));
    feed.replace(alertResponse({ acknowledgedAt: '2026-12-15T14:00:00Z' }));
    expect(feed.alerts()[0].acknowledgedAt).toBe('2026-12-15T14:00:00Z');
    feed.refresh();
    expectList().flush(page([alertResponse()]));
  });

  it('stop deja de consultar', () => {
    feed.watch('linea-105');
    expectList().flush(page([alertResponse()]));
    feed.stop();
    expect(feed.alerts()).toEqual([]);
    expect(feed.status()).toBe('idle');
    vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS * 2);
    http.expectNone(`${TEST_API}/admin/alerts`);
  });

  it('con keepPollingWhenHidden sigue consultando y avisando con la pestaña oculta', () => {
    let hidden = false;
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => hidden });
    const setHidden = (value: boolean) => {
      hidden = value;
      document.dispatchEvent(new Event('visibilitychange'));
    };
    try {
      feed.watch('linea-105');
      expectList().flush(page([alertResponse()]));

      setHidden(true);
      vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS * 2);
      http.expectNone((request) => request.url === `${TEST_API}/admin/alerts`);

      feed.keepPollingWhenHidden(true);
      const nueva = alertResponse({ id: 'alerta-2', busId: 'bus-12', internalNumber: '12' });
      expectList().flush(page([nueva, alertResponse()]));
      expect(opened).toEqual([[nueva]]);
      vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS);
      expectList().flush(page([nueva, alertResponse()]));

      feed.keepPollingWhenHidden(false);
      vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS * 2);
      http.expectNone((request) => request.url === `${TEST_API}/admin/alerts`);
    } finally {
      delete (document as { hidden?: boolean }).hidden;
    }
  });
});
