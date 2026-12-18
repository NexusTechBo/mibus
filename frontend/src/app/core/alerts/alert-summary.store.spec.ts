import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { providePanelTesting, TEST_API } from '../../testing/panel-testing';
import { ALERT_SUMMARY_POLL_MS, AlertSummaryStore } from './alert-summary.store';

const SUMMARY_URL = `${TEST_API}/admin/alerts/summary`;

function summary(open: number, openUnacknowledged: number) {
  return { open, openUnacknowledged, byType: { offRoute: open, stopped: 0, noSignal: 0 } };
}

describe('AlertSummaryStore', () => {
  let http: HttpTestingController;
  let store: AlertSummaryStore;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(AlertSummaryStore);
  });

  afterEach(() => {
    store.watch(null);
    http.verify();
    vi.useRealTimers();
  });

  it('cuenta las alertas sin atender de la central cada 30 s con ETag', () => {
    store.watch('t1');
    const first = http.expectOne(SUMMARY_URL);
    expect(first.request.params.has('lineId')).toBe(false);
    first.flush(summary(3, 2), { headers: { ETag: 'W/"s1"' } });
    expect(store.pendingCount()).toBe(2);

    vi.advanceTimersByTime(ALERT_SUMMARY_POLL_MS);
    const second = http.expectOne(SUMMARY_URL);
    expect(second.request.headers.get('If-None-Match')).toBe('W/"s1"');
    second.flush(null, { status: 304, statusText: 'Not Modified' });
    expect(store.pendingCount()).toBe(2);

    store.refresh();
    http.expectOne(SUMMARY_URL).flush(summary(3, 1));
    expect(store.pendingCount()).toBe(1);
  });

  it('sin central no consulta y al salir limpia el contador', () => {
    store.watch(null);
    http.expectNone(SUMMARY_URL);
    store.watch('t1');
    http.expectOne(SUMMARY_URL).flush(summary(1, 1));
    store.watch(null);
    expect(store.pendingCount()).toBe(0);
    vi.advanceTimersByTime(ALERT_SUMMARY_POLL_MS * 2);
    http.expectNone(SUMMARY_URL);
  });

  it('al cambiar de central empieza de cero', () => {
    store.watch('t1');
    http.expectOne(SUMMARY_URL).flush(summary(4, 4), { headers: { ETag: 'W/"s1"' } });
    store.watch('t2');
    expect(store.pendingCount()).toBe(0);
    const request = http.expectOne(SUMMARY_URL);
    expect(request.request.headers.has('If-None-Match')).toBe(false);
    request.flush(summary(0, 0));
  });
});
