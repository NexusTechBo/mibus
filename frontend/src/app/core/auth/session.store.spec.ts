import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injectable } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Subject } from 'rxjs';
import { apiCredentialsInterceptor } from '../api/api-credentials.interceptor';
import { provideApiClient } from '../api/provide-api-client';
import { API_BASE_URL } from '../config/api-base-url';
import { sessionRefreshInterceptor } from './session-refresh.interceptor';
import {
  CONFLICT_PAUSE_MS,
  MIN_RENEW_DELAY_MS,
  RENEW_BEFORE_EXPIRY_MS,
  RENEW_JITTER_MS,
  REFRESH_TIMEOUT_MS,
  RETRY_DELAYS_MS,
  SessionStore,
  SessionUnavailableError,
} from './session.store';
import { SESSION_TIMING, SessionMessage, TabCoordinator } from './tab-coordinator';
import { FIXTURE_NOW, me } from '../../testing/session-fixtures';

const API = 'http://api.test';
const NOW = FIXTURE_NOW;
const MINUTE = 60 * 1000;
const SESSION_SECONDS = 900;
const FIRST_RENEWAL_MS = SESSION_SECONDS * 1000 - RENEW_BEFORE_EXPIRY_MS;
const UNAVAILABLE = { status: 503, statusText: 'Service Unavailable' };
const UNAUTHORIZED = { status: 401, statusText: 'Unauthorized' };

function refreshed(minutesFromNow: number, seconds = SESSION_SECONDS) {
  return {
    sessionExpiresAt: new Date(Date.now() + minutesFromNow * MINUTE).toISOString(),
    sessionExpiresInSeconds: seconds,
  };
}

@Injectable()
class FakeTabCoordinator {
  readonly incoming = new Subject<SessionMessage>();
  readonly messages$ = this.incoming.asObservable();
  readonly posted: SessionMessage[] = [];
  beforeLock: (() => void) | null = null;

  post(message: SessionMessage): void {
    this.posted.push(message);
  }

  async withRefreshLock<T>(task: () => Promise<T>): Promise<T> {
    await Promise.resolve();
    this.beforeLock?.();
    return task();
  }
}

describe('SessionStore', () => {
  let http: HttpTestingController;
  let store: SessionStore;
  let router: Router;
  let tabs: FakeTabCoordinator;
  let randomValue: number;

  async function settle(ms = 0): Promise<void> {
    await vi.advanceTimersByTimeAsync(ms);
  }

  beforeEach(() => {
    vi.useFakeTimers({
      toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval', 'Date', 'performance'],
    });
    vi.setSystemTime(NOW);
    randomValue = 0;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([apiCredentialsInterceptor, sessionRefreshInterceptor])),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
        { provide: TabCoordinator, useClass: FakeTabCoordinator },
        {
          provide: SESSION_TIMING,
          useValue: { now: () => performance.now(), random: () => randomValue },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(SessionStore);
    router = TestBed.inject(Router);
    tabs = TestBed.inject(TabCoordinator) as unknown as FakeTabCoordinator;
    vi.spyOn(router, 'navigate').mockResolvedValue(true);
    vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
  });

  afterEach(() => {
    http.verify();
    TestBed.resetTestingModule();
    vi.useRealTimers();
  });

  describe('carga', () => {
    it('expone el usuario, el rol y el vencimiento al iniciar la sesión', () => {
      store.start(me());

      expect(store.isAuthenticated()).toBe(true);
      expect(store.role()).toBe('TenantAdmin');
      expect(store.isTenantStaff()).toBe(true);
      expect(store.tenant()?.slug).toBe('central-prueba');
      expect(store.user()).not.toHaveProperty('sessionExpiresAt');
      expect(store.user()).not.toHaveProperty('sessionExpiresInSeconds');
      expect(store.sessionExpiresAt()?.toISOString()).toBe('2026-12-14T15:15:00.000Z');
    });

    it('estima el desfase entre el reloj del servidor y el del equipo', async () => {
      const serverNow = NOW.getTime() + 13 * MINUTE;
      store.start(
        me({
          sessionExpiresAt: new Date(serverNow + 900_000).toISOString(),
          sessionExpiresInSeconds: 900,
        }),
      );
      expect(store.serverClockOffsetMs()).toBe(13 * MINUTE);

      tabs.incoming.next({
        type: 'renewed',
        userId: 'u1',
        sessionExpiresAt: new Date(NOW.getTime() - 2 * MINUTE + 600_000).toISOString(),
        sessionExpiresInSeconds: 600,
      });
      expect(store.serverClockOffsetMs()).toBe(-2 * MINUTE);
    });

    it('carga la sesión desde /auth/me una sola vez aunque la pidan varios', async () => {
      const first = store.ensureLoaded();
      const second = store.ensureLoaded();
      http.expectOne(`${API}/auth/me`).flush(me({ role: 'PlatformAdmin', tenant: null }));

      expect(await first).toMatchObject({ role: 'PlatformAdmin' });
      expect(await second).toMatchObject({ role: 'PlatformAdmin' });
      expect(store.isTenantStaff()).toBe(false);
      expect(await store.ensureLoaded()).toMatchObject({ id: 'u1' });
      http.expectNone(`${API}/auth/me`);
    });

    it('sin sesión devuelve null después de intentar renovar', async () => {
      const loading = store.ensureLoaded();
      http.expectOne(`${API}/auth/me`).flush({}, UNAUTHORIZED);
      await settle();
      http.expectOne(`${API}/auth/refresh`).flush({ type: 'invalid-refresh-token' }, UNAUTHORIZED);

      expect(await loading).toBeNull();
      expect(store.isAuthenticated()).toBe(false);
      expect(router.navigate).not.toHaveBeenCalled();
    });

    it('relee el perfil para mostrar el nombre nuevo sin cambiar de identidad', async () => {
      store.start(me());
      const reloading = store.reloadProfile();
      http.expectOne(`${API}/auth/me`).flush(me({ fullName: 'Ana Rojas Vargas' }));
      await reloading;

      expect(store.user()?.fullName).toBe('Ana Rojas Vargas');
      expect(router.navigateByUrl).not.toHaveBeenCalled();
    });

    it('distingue un servidor caído o sin red de una sesión inexistente', async () => {
      const down = store.ensureLoaded();
      http.expectOne(`${API}/auth/me`).flush('', UNAVAILABLE);
      await expect(down).rejects.toBeInstanceOf(SessionUnavailableError);

      const offline = store.ensureLoaded();
      http.expectOne(`${API}/auth/me`).error(new ProgressEvent('error'));
      await expect(offline).rejects.toBeInstanceOf(SessionUnavailableError);

      http.expectNone(`${API}/auth/refresh`);
      expect(store.isAuthenticated()).toBe(false);
    });
  });

  describe('renovación programada', () => {
    it('renueva 2 minutos antes según sessionExpiresInSeconds y vuelve a programar', async () => {
      const renewed: Date[] = [];
      store.renewed$.subscribe((expiry) => renewed.push(expiry));
      store.start(me());

      await settle(FIRST_RENEWAL_MS - 1);
      http.expectNone(`${API}/auth/refresh`);

      await settle(1);
      const refresh = http.expectOne(`${API}/auth/refresh`);
      expect(refresh.request.method).toBe('POST');
      expect(refresh.request.withCredentials).toBe(true);
      refresh.flush(refreshed(15));
      await settle();

      expect(store.sessionExpiresAt()?.toISOString()).toBe('2026-12-14T15:28:00.000Z');
      expect(renewed.map((date) => date.toISOString())).toEqual(['2026-12-14T15:28:00.000Z']);
      expect(tabs.posted).toContainEqual({
        type: 'renewed',
        userId: 'u1',
        sessionExpiresAt: '2026-12-14T15:28:00.000Z',
        sessionExpiresInSeconds: SESSION_SECONDS,
      });

      await settle(FIRST_RENEWAL_MS);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
      expect(renewed).toHaveLength(2);
    });

    it.each([
      ['adelantado', 20],
      ['atrasado', -20],
    ])('no depende del reloj local %s %i minutos', async (_label, skewMinutes) => {
      vi.setSystemTime(NOW.getTime() + skewMinutes * MINUTE);
      store.start(
        me({
          sessionExpiresAt: new Date(NOW.getTime() + 15 * MINUTE).toISOString(),
          sessionExpiresInSeconds: SESSION_SECONDS,
        }),
      );

      await settle(FIRST_RENEWAL_MS - 1);
      http.expectNone(`${API}/auth/refresh`);
      await settle(1);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
      expect(store.isAuthenticated()).toBe(true);
    });

    it('espera al menos 30 s aunque la sesión venza en menos de 2 minutos', async () => {
      store.start(me({ sessionExpiresInSeconds: 60 }));

      await settle(MIN_RENEW_DELAY_MS - 1);
      http.expectNone(`${API}/auth/refresh`);
      await settle(1);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
    });

    it('suma una variación aleatoria para que las pestañas no renueven a la vez', async () => {
      randomValue = 0.5;
      store.start(me());

      await settle(FIRST_RENEWAL_MS + RENEW_JITTER_MS / 2 - 1);
      http.expectNone(`${API}/auth/refresh`);
      await settle(1);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
    });

    it('reintenta con espera creciente ante fallas transitorias y avisa mientras tanto', async () => {
      store.start(me());
      await settle(FIRST_RENEWAL_MS);
      http.expectOne(`${API}/auth/refresh`).flush('', UNAVAILABLE);
      await settle();
      expect(store.renewalIssue()).toBe('retrying');
      expect(store.isAuthenticated()).toBe(true);

      await settle(RETRY_DELAYS_MS[0] - 1);
      http.expectNone(`${API}/auth/refresh`);
      await settle(1);
      http.expectOne(`${API}/auth/refresh`).error(new ProgressEvent('error'));
      await settle();

      await settle(RETRY_DELAYS_MS[1]);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
      expect(store.renewalIssue()).toBeNull();
      expect(store.sessionExpiresAt()?.toISOString()).toBe('2026-12-14T15:28:15.000Z');
    });

    it('si el refresh no responde lo corta a los 15 s y reintenta', async () => {
      store.start(me());
      await settle(FIRST_RENEWAL_MS);
      const hung = http.expectOne(`${API}/auth/refresh`);

      await settle(REFRESH_TIMEOUT_MS - 1);
      expect(hung.cancelled).toBe(false);
      await settle(1);
      expect(hung.cancelled).toBe(true);
      expect(store.renewalIssue()).toBe('retrying');
      expect(store.isAuthenticated()).toBe(true);

      await settle(RETRY_DELAYS_MS[0]);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
      expect(store.renewalIssue()).toBeNull();
    });

    it('respeta Retry-After ante 429', async () => {
      store.start(me());
      await settle(FIRST_RENEWAL_MS);
      http.expectOne(`${API}/auth/refresh`).flush('', {
        status: 429,
        statusText: 'Too Many Requests',
        headers: { 'Retry-After': '30' },
      });
      await settle(29_999);
      http.expectNone(`${API}/auth/refresh`);
      await settle(1);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
      expect(store.renewalIssue()).toBeNull();
    });

    it('si no alcanza el tiempo antes del vencimiento avisa la falla y permite reintentar', async () => {
      store.start(me({ sessionExpiresInSeconds: 150 }));
      await settle(MIN_RENEW_DELAY_MS);
      for (const delay of RETRY_DELAYS_MS) {
        http
          .expectOne(`${API}/auth/refresh`)
          .flush({ type: 'origin-not-allowed' }, { status: 403, statusText: 'Forbidden' });
        await settle();
        if (store.renewalIssue() === 'failed') {
          break;
        }
        await settle(delay);
      }

      expect(store.renewalIssue()).toBe('failed');
      expect(store.isAuthenticated()).toBe(true);
      await settle(10 * MINUTE);
      http.expectNone(`${API}/auth/refresh`);

      store.retryRenewal();
      await settle();
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
      expect(store.renewalIssue()).toBeNull();
    });

    it('si el refresh programado responde 401 cierra la sesión y vuelve a /login', async () => {
      store.start(me());
      await settle(FIRST_RENEWAL_MS);
      http.expectOne(`${API}/auth/refresh`).flush({ type: 'invalid-refresh-token' }, UNAUTHORIZED);
      await settle();

      expect(store.isAuthenticated()).toBe(false);
      expect(store.sessionExpiresAt()).toBeNull();
      expect(router.navigate).toHaveBeenCalledWith(['/login'], {
        queryParams: { motivo: 'expirada', returnUrl: '/' },
      });
      await settle(60 * MINUTE);
      http.expectNone(`${API}/auth/refresh`);
    });
  });

  describe('refresh bajo demanda', () => {
    it('comparte un solo refresh entre llamadas simultáneas', async () => {
      store.start(me());
      const outcomes: string[] = [];
      store.renew().subscribe((outcome) => outcomes.push(outcome));
      store.renew().subscribe((outcome) => outcomes.push(outcome));
      store.renew().subscribe((outcome) => outcomes.push(outcome));
      await settle();

      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
      expect(outcomes).toEqual(['renewed', 'renewed', 'renewed']);

      await settle(MINUTE);
      store.renew().subscribe();
      await settle();
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
    });

    it('ante 409 refresh-conflict hace una pausa y toma el vencimiento nuevo de /auth/me', async () => {
      const renewed: Date[] = [];
      store.renewed$.subscribe((expiry) => renewed.push(expiry));
      store.start(me());
      let outcome: string | undefined;
      store.renew().subscribe((value) => (outcome = value));
      await settle();

      http
        .expectOne(`${API}/auth/refresh`)
        .flush({ type: 'refresh-conflict' }, { status: 409, statusText: 'Conflict' });
      await settle(CONFLICT_PAUSE_MS - 1);
      expect(outcome).toBeUndefined();
      await settle(1);
      expect(outcome).toBe('conflict');

      http.expectOne(`${API}/auth/me`).flush(me({ sessionExpiresInSeconds: 840 }));
      await settle();
      expect(renewed).toHaveLength(1);
      expect(store.isAuthenticated()).toBe(true);
      await settle(840 * 1000 - RENEW_BEFORE_EXPIRY_MS);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
    });

    it('si /auth/me falla después del 409 lo reintenta', async () => {
      store.start(me());
      store.renew().subscribe();
      await settle();
      http
        .expectOne(`${API}/auth/refresh`)
        .flush({ type: 'refresh-conflict' }, { status: 409, statusText: 'Conflict' });
      await settle(CONFLICT_PAUSE_MS);

      http.expectOne(`${API}/auth/me`).flush('', UNAVAILABLE);
      await settle();
      expect(store.renewalIssue()).toBe('retrying');
      await settle(RETRY_DELAYS_MS[0]);
      http.expectOne(`${API}/auth/me`).flush(me());
      await settle();
      expect(store.renewalIssue()).toBeNull();
    });

    it('si /auth/me después del 409 trae otro usuario recarga la sesión', async () => {
      store.start(me());
      store.renew().subscribe();
      await settle();
      http
        .expectOne(`${API}/auth/refresh`)
        .flush({ type: 'refresh-conflict' }, { status: 409, statusText: 'Conflict' });
      await settle(CONFLICT_PAUSE_MS);
      http.expectOne(`${API}/auth/me`).flush(me({ id: 'u2', role: 'PlatformAdmin', tenant: null }));
      await settle();

      expect(store.user()?.id).toBe('u2');
      expect(router.navigateByUrl).toHaveBeenCalledWith('/plataforma');
    });

    it('si el refresh responde 401 cierra la sesión y vuelve a /login', async () => {
      store.start(me());
      let failed = false;
      store.renew().subscribe({ error: () => (failed = true) });
      await settle();

      http.expectOne(`${API}/auth/refresh`).flush({ type: 'invalid-refresh-token' }, UNAUTHORIZED);
      await settle();

      expect(failed).toBe(true);
      expect(store.isAuthenticated()).toBe(false);
      expect(router.navigate).toHaveBeenCalledWith(['/login'], {
        queryParams: { motivo: 'expirada', returnUrl: '/' },
      });
    });

    it('si el refresh responde 403 no lo oculta: avisa la falla', async () => {
      store.start(me());
      let failed = false;
      store.renew().subscribe({ error: () => (failed = true) });
      await settle();
      http
        .expectOne(`${API}/auth/refresh`)
        .flush({ type: 'origin-not-allowed' }, { status: 403, statusText: 'Forbidden' });
      await settle();

      expect(failed).toBe(true);
      expect(store.renewalIssue()).toBe('failed');
      expect(store.isAuthenticated()).toBe(true);
    });
  });

  describe('varias pestañas', () => {
    it('al iniciar sesión lo avisa a las otras pestañas', () => {
      store.signIn(me());
      expect(tabs.posted).toEqual([{ type: 'login', userId: 'u1' }]);
    });

    it('si otra pestaña renovó mientras esperaba el lock no vuelve a pedir refresh', async () => {
      const renewed: Date[] = [];
      store.renewed$.subscribe((expiry) => renewed.push(expiry));
      store.start(me());
      tabs.beforeLock = () =>
        tabs.incoming.next({ type: 'renewed', userId: 'u1', ...refreshed(15) });
      let outcome: string | undefined;
      store.renew().subscribe((value) => (outcome = value));
      await settle();

      http.expectNone(`${API}/auth/refresh`);
      expect(outcome).toBe('renewed');
      expect(renewed).toHaveLength(1);
    });

    it('toma el vencimiento que renovó otra pestaña y reprograma su renovación', async () => {
      store.start(me());
      await settle(5 * MINUTE);
      tabs.incoming.next({ type: 'renewed', userId: 'u1', ...refreshed(15) });

      await settle(FIRST_RENEWAL_MS - 5 * MINUTE);
      http.expectNone(`${API}/auth/refresh`);
      await settle(5 * MINUTE);
      http.expectOne(`${API}/auth/refresh`).flush(refreshed(15));
      await settle();
    });

    it('si otra pestaña cerró la sesión limpia el estado y va a /login', async () => {
      store.start(me());
      tabs.incoming.next({ type: 'logout' });

      expect(store.isAuthenticated()).toBe(false);
      expect(router.navigateByUrl).toHaveBeenCalledWith('/login');
      await settle(60 * MINUTE);
      http.expectNone(`${API}/auth/refresh`);
    });

    it('si otra pestaña inició sesión carga la sesión', async () => {
      tabs.incoming.next({ type: 'login', userId: 'u1' });
      http.expectOne(`${API}/auth/me`).flush(me());
      await settle();
      expect(store.user()?.id).toBe('u1');
    });

    it('si otra pestaña inició sesión con otro usuario recarga la identidad', async () => {
      store.start(me());
      tabs.incoming.next({ type: 'login', userId: 'u2' });
      http.expectOne(`${API}/auth/me`).flush(me({ id: 'u2', role: 'TenantOperator' }));
      await settle();

      expect(store.user()?.id).toBe('u2');
      expect(store.role()).toBe('TenantOperator');
      expect(router.navigateByUrl).toHaveBeenCalledWith('/monitoreo');
    });

    it('si cambió la central del usuario también recarga la sesión', async () => {
      store.start(me());
      tabs.incoming.next({ type: 'renewed', userId: 'u9', ...refreshed(15) });
      http
        .expectOne(`${API}/auth/me`)
        .flush(me({ tenant: { id: 't2', name: 'Otra central', slug: 'otra' } }));
      await settle();

      expect(store.tenant()?.id).toBe('t2');
      expect(router.navigateByUrl).toHaveBeenCalledWith('/monitoreo');
    });

    it('si no puede releer la identidad por el servidor no cierra la sesión y reintenta', async () => {
      store.start(me());
      tabs.incoming.next({ type: 'renewed', userId: 'u9', ...refreshed(15) });
      http.expectOne(`${API}/auth/me`).flush('', UNAVAILABLE);
      await settle();

      expect(store.isAuthenticated()).toBe(true);
      expect(store.renewalIssue()).toBe('retrying');
      expect(router.navigateByUrl).not.toHaveBeenCalled();

      await settle(RETRY_DELAYS_MS[0]);
      http.expectOne(`${API}/auth/me`).flush(me());
      await settle();
      expect(store.renewalIssue()).toBeNull();
      expect(store.user()?.id).toBe('u1');
    });
  });

  describe('logout', () => {
    it('cierra la sesión aunque falle el servidor, lo avisa y cancela la renovación', async () => {
      store.start(me());
      const lock = vi.spyOn(tabs, 'withRefreshLock');
      const logout = store.logout();
      tabs.incoming.next({ type: 'login', userId: 'u2' });
      http.expectNone(`${API}/auth/me`);
      expect(lock).toHaveBeenCalledTimes(1);
      await settle();

      const request = http.expectOne(`${API}/auth/logout`);
      expect(request.request.method).toBe('POST');
      request.flush('', { status: 500, statusText: 'Error' });
      await logout;

      expect(store.isAuthenticated()).toBe(false);
      expect(tabs.posted).toContainEqual({ type: 'logout' });
      expect(router.navigateByUrl).toHaveBeenCalledWith('/login');
      await settle(60 * MINUTE);
      http.expectNone(`${API}/auth/refresh`);
    });
  });
});
