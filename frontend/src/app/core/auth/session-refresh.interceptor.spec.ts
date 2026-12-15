import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../../api/services/auth.service';
import { LinesService } from '../../api/services/lines.service';
import { apiCredentialsInterceptor } from '../api/api-credentials.interceptor';
import { provideApiClient } from '../api/provide-api-client';
import { API_BASE_URL } from '../config/api-base-url';
import { withoutSessionRefresh } from './session-context';
import { sessionRefreshInterceptor } from './session-refresh.interceptor';
import { CONFLICT_PAUSE_MS, RENEW_BEFORE_EXPIRY_MS, SessionStore } from './session.store';
import { SESSION_TIMING } from './tab-coordinator';
import { me } from '../../testing/session-fixtures';

const API = 'http://api.test';
const UNAUTHORIZED = { status: 401, statusText: 'Unauthorized' };
const page = { items: [], page: 1, pageSize: 20, total: 0 };
const renewedSession = {
  sessionExpiresAt: '2099-01-01T00:15:00Z',
  sessionExpiresInSeconds: 900,
};

describe('sessionRefreshInterceptor', () => {
  let http: HttpTestingController;
  let lines: LinesService;
  let store: SessionStore;
  let router: Router;

  async function settle(ms = 0): Promise<void> {
    await vi.advanceTimersByTimeAsync(ms);
  }

  beforeEach(() => {
    vi.useFakeTimers({
      toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval', 'Date', 'performance'],
    });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([apiCredentialsInterceptor, sessionRefreshInterceptor])),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
        { provide: SESSION_TIMING, useValue: { now: () => performance.now(), random: () => 0 } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    lines = TestBed.inject(LinesService);
    store = TestBed.inject(SessionStore);
    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigate').mockResolvedValue(true);
    store.start(me());
  });

  afterEach(() => {
    http.verify();
    TestBed.resetTestingModule();
    vi.useRealTimers();
  });

  function pendingLines() {
    return http.match((request) => request.url === `${API}/admin/lines`);
  }

  it('ante varias peticiones con 401 hace un solo refresh y las reintenta todas', async () => {
    const results = [1, 2, 3].map((n) => firstValueFrom(lines.listLines({ page: n })));
    for (const request of pendingLines()) {
      request.flush({}, UNAUTHORIZED);
    }
    await settle();

    const refreshes = http.match(`${API}/auth/refresh`);
    expect(refreshes).toHaveLength(1);
    refreshes[0].flush(renewedSession);
    await settle();

    const retries = pendingLines();
    expect(retries.map((request) => request.request.params.get('page'))).toEqual(['1', '2', '3']);
    expect(retries.every((request) => request.request.withCredentials)).toBe(true);
    for (const request of retries) {
      request.flush(page);
    }

    expect(await Promise.all(results)).toEqual([page, page, page]);
    expect(store.sessionExpiresAt()?.toISOString()).toBe('2099-01-01T00:15:00.000Z');
  });

  it('ante 409 refresh-conflict reintenta la petición con las cookies de la otra pestaña', async () => {
    const result = firstValueFrom(lines.listLines());
    http.expectOne(`${API}/admin/lines`).flush({}, UNAUTHORIZED);
    await settle();
    http
      .expectOne(`${API}/auth/refresh`)
      .flush({ type: 'refresh-conflict' }, { status: 409, statusText: 'Conflict' });
    await settle(CONFLICT_PAUSE_MS);

    http.expectOne(`${API}/admin/lines`).flush(page);
    http.expectOne(`${API}/auth/me`).flush(me());
    await settle();

    expect(await result).toEqual(page);
    expect(store.isAuthenticated()).toBe(true);
  });

  it('si el refresh responde 401 devuelve el error original y vuelve a /login', async () => {
    const result = firstValueFrom(lines.listLines());
    http.expectOne(`${API}/admin/lines`).flush({ title: 'original' }, UNAUTHORIZED);
    await settle();
    http.expectOne(`${API}/auth/refresh`).flush({ type: 'invalid-refresh-token' }, UNAUTHORIZED);

    await expect(result).rejects.toMatchObject({ status: 401, url: `${API}/admin/lines` });
    expect(store.isAuthenticated()).toBe(false);
    expect(router.navigate).toHaveBeenCalledWith(
      ['/login'],
      expect.objectContaining({ queryParams: expect.objectContaining({ motivo: 'expirada' }) }),
    );
  });

  it('no reintenta más de una vez si la petición vuelve a dar 401', async () => {
    const result = firstValueFrom(lines.listLines());
    http.expectOne(`${API}/admin/lines`).flush({}, UNAUTHORIZED);
    await settle();
    http.expectOne(`${API}/auth/refresh`).flush(renewedSession);
    await settle();
    http.expectOne(`${API}/admin/lines`).flush({}, UNAUTHORIZED);

    await expect(result).rejects.toMatchObject({ status: 401 });
    http.expectNone(`${API}/auth/refresh`);
  });

  it('no renueva ante 401 invalid-credentials (contraseña o código incorrecto)', async () => {
    const result = firstValueFrom(
      TestBed.inject(AuthService).changePassword({
        body: { currentPassword: 'mala', newPassword: 'nueva-clave-1' },
      }),
    );
    http
      .expectOne(`${API}/auth/password/change`)
      .flush(JSON.stringify({ type: 'invalid-credentials' }), UNAUTHORIZED);

    await expect(result).rejects.toMatchObject({ status: 401 });
    http.expectNone(`${API}/auth/refresh`);
    expect(store.isAuthenticated()).toBe(true);
  });

  it('no renueva peticiones marcadas ni de otros orígenes', async () => {
    const marked = firstValueFrom(
      TestBed.inject(AuthService).login(
        { body: { email: 'a@b.bo', password: 'x' } },
        withoutSessionRefresh(),
      ),
    );
    http.expectOne(`${API}/auth/login`).flush({ type: 'invalid-credentials' }, UNAUTHORIZED);
    await expect(marked).rejects.toMatchObject({ status: 401 });

    const external = firstValueFrom(TestBed.inject(HttpClient).get('https://tiles.example.com/a'));
    http.expectOne('https://tiles.example.com/a').flush({}, UNAUTHORIZED);
    await expect(external).rejects.toMatchObject({ status: 401 });

    http.expectNone(`${API}/auth/refresh`);
  });

  it('una petición con 401 comparte el refresh programado que ya está en curso', async () => {
    await settle(900 * 1000 - RENEW_BEFORE_EXPIRY_MS);
    const scheduled = http.expectOne(`${API}/auth/refresh`);

    const result = firstValueFrom(lines.listLines());
    http.expectOne(`${API}/admin/lines`).flush({}, UNAUTHORIZED);
    await settle();
    http.expectNone(`${API}/auth/refresh`);

    scheduled.flush(renewedSession);
    await settle();
    http.expectOne(`${API}/admin/lines`).flush(page);
    expect(await result).toEqual(page);
  });

  it('si el refresh falla por el servidor propaga ese error sin cerrar la sesión', async () => {
    const result = firstValueFrom(lines.listLines());
    http.expectOne(`${API}/admin/lines`).flush({}, UNAUTHORIZED);
    await settle();
    http.expectOne(`${API}/auth/refresh`).flush('', { status: 503, statusText: 'Unavailable' });

    await expect(result).rejects.toMatchObject({ status: 503, url: `${API}/auth/refresh` });
    expect(store.isAuthenticated()).toBe(true);
    expect(store.renewalIssue()).toBe('failed');
  });

  it('deja pasar otros errores sin renovar', async () => {
    const result = firstValueFrom(lines.listLines());
    http.expectOne(`${API}/admin/lines`).flush({}, { status: 403, statusText: 'Forbidden' });
    await expect(result).rejects.toMatchObject({ status: 403 });
    http.expectNone(`${API}/auth/refresh`);
  });
});
