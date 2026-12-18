import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';
import { sessionRefreshInterceptor } from '../auth/session-refresh.interceptor';
import { SessionStore } from '../auth/session.store';
import { API_BASE_URL } from '../config/api-base-url';
import { conditionalRequestInterceptor } from './conditional-request';
import { EtagPoller } from './etag-poller';

const URL = 'http://api.test/datos';

class FakeDocument extends EventTarget {
  hidden = false;

  setHidden(hidden: boolean): void {
    this.hidden = hidden;
    this.dispatchEvent(new Event('visibilitychange'));
  }
}

describe('EtagPoller', () => {
  let http: HttpTestingController;
  let page: FakeDocument;
  let values: string[];
  let notModified: number;
  let errors: number;
  let poller: EtagPoller<{ value: string }>;
  let renewal: Subject<void>;
  let renewals: number;

  beforeEach(() => {
    vi.useFakeTimers();
    renewal = new Subject<void>();
    renewals = 0;
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(
          withInterceptors([conditionalRequestInterceptor, sessionRefreshInterceptor]),
        ),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: 'http://api.test' },
        {
          provide: SessionStore,
          useValue: {
            renew: () => {
              renewals += 1;
              return renewal;
            },
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const client = TestBed.inject(HttpClient);
    page = new FakeDocument();
    values = [];
    notModified = 0;
    errors = 0;
    poller = new EtagPoller(
      {
        intervalMs: 15_000,
        request: (context) => client.get<{ value: string }>(URL, { observe: 'response', context }),
        onValue: (body) => values.push(body.value),
        onNotModified: () => (notModified += 1),
        onError: () => (errors += 1),
      },
      page as unknown as Document,
    );
  });

  afterEach(() => {
    poller.stop();
    http.verify();
    vi.useRealTimers();
  });

  it('pide enseguida, guarda el ETag y lo manda en la siguiente consulta', () => {
    poller.start();
    const first = http.expectOne(URL);
    expect(first.request.headers.has('If-None-Match')).toBe(false);
    first.flush({ value: 'a' }, { headers: { ETag: 'W/"uno"' } });
    expect(values).toEqual(['a']);

    vi.advanceTimersByTime(15_000);
    const second = http.expectOne(URL);
    expect(second.request.headers.get('If-None-Match')).toBe('W/"uno"');
    second.flush(null, { status: 304, statusText: 'Not Modified' });
    expect(notModified).toBe(1);
    expect(values).toEqual(['a']);
    expect(errors).toBe(0);

    vi.advanceTimersByTime(15_000);
    http.expectOne(URL).flush({ value: 'b' }, { headers: { ETag: 'W/"dos"' } });
    expect(values).toEqual(['a', 'b']);
  });

  it('sin ETag legible no manda If-None-Match', () => {
    poller.start();
    http.expectOne(URL).flush({ value: 'a' });
    vi.advanceTimersByTime(15_000);
    expect(http.expectOne(URL).request.headers.has('If-None-Match')).toBe(false);
  });

  it('se pausa con la pestaña oculta y consulta enseguida al volver', () => {
    poller.start();
    http.expectOne(URL).flush({ value: 'a' }, { headers: { ETag: 'W/"uno"' } });

    page.setHidden(true);
    vi.advanceTimersByTime(60_000);
    http.expectNone(URL);

    page.setHidden(false);
    const resumed = http.expectOne(URL);
    expect(resumed.request.headers.get('If-None-Match')).toBe('W/"uno"');
    resumed.flush(null, { status: 304, statusText: 'Not Modified' });

    vi.advanceTimersByTime(15_000);
    http.expectOne(URL).flush(null, { status: 304, statusText: 'Not Modified' });
  });

  it('no arranca a consultar si la pestaña ya está oculta', () => {
    page.hidden = true;
    poller.start();
    vi.advanceTimersByTime(30_000);
    http.expectNone(URL);
    page.setHidden(false);
    http.expectOne(URL).flush({ value: 'a' });
  });

  it('avisa los errores y sigue consultando', () => {
    poller.start();
    http.expectOne(URL).flush(null, { status: 500, statusText: 'Error' });
    expect(errors).toBe(1);
    vi.advanceTimersByTime(15_000);
    http.expectOne(URL).flush({ value: 'a' });
    expect(values).toEqual(['a']);
  });

  it('restart descarta el ETag y la consulta en curso; stop deja de consultar', () => {
    poller.start();
    http.expectOne(URL).flush({ value: 'a' }, { headers: { ETag: 'W/"uno"' } });
    vi.advanceTimersByTime(15_000);
    const pending = http.expectOne(URL);

    poller.restart();
    expect(pending.cancelled).toBe(true);
    const fresh = http.expectOne(URL);
    expect(fresh.request.headers.has('If-None-Match')).toBe(false);
    fresh.flush({ value: 'b' });

    poller.stop();
    vi.advanceTimersByTime(60_000);
    page.setHidden(false);
    http.expectNone(URL);
    expect(values).toEqual(['a', 'b']);
  });

  it('refresh consulta enseguida solo si está corriendo', () => {
    poller.refresh();
    http.expectNone(URL);
    poller.start();
    http.expectOne(URL).flush({ value: 'a' });
    poller.refresh();
    http.expectOne(URL).flush({ value: 'b' });
    expect(values).toEqual(['a', 'b']);
  });

  it('con pauseWhenHidden en falso sigue consultando con la pestaña oculta', () => {
    poller.start();
    http.expectOne(URL).flush({ value: 'a' });
    page.setHidden(true);
    vi.advanceTimersByTime(30_000);
    http.expectNone(URL);

    poller.setPauseWhenHidden(false);
    http.expectOne(URL).flush({ value: 'b' });
    vi.advanceTimersByTime(15_000);
    http.expectOne(URL).flush({ value: 'c' });
    expect(values).toEqual(['a', 'b', 'c']);

    poller.setPauseWhenHidden(true);
    vi.advanceTimersByTime(60_000);
    http.expectNone(URL);
    poller.refresh();
    http.expectNone(URL);
  });

  it('corta una consulta colgada al cumplirse el intervalo y vuelve a consultar', () => {
    poller.start();
    const hung = http.expectOne(URL);

    vi.advanceTimersByTime(15_000);
    expect(hung.cancelled).toBe(true);
    expect(errors).toBe(1);
    http.expectOne(URL).flush({ value: 'a' });

    vi.advanceTimersByTime(15_000);
    http.expectOne(URL).flush({ value: 'b' });
    expect(values).toEqual(['a', 'b']);
  });

  it('con un 401 renueva la sesión y repite la consulta con el mismo ETag', () => {
    poller.start();
    http.expectOne(URL).flush({ value: 'a' }, { headers: { ETag: 'W/"uno"' } });

    vi.advanceTimersByTime(15_000);
    http.expectOne(URL).flush(null, { status: 401, statusText: 'Unauthorized' });
    expect(renewals).toBe(1);
    http.expectNone(URL);

    renewal.next();
    renewal.complete();
    const retry = http.expectOne(URL);
    expect(retry.request.headers.get('If-None-Match')).toBe('W/"uno"');
    retry.flush(null, { status: 304, statusText: 'Not Modified' });
    expect(notModified).toBe(1);
    expect(errors).toBe(0);

    vi.advanceTimersByTime(15_000);
    http.expectOne(URL).flush({ value: 'b' });
    expect(values).toEqual(['a', 'b']);
  });
});
