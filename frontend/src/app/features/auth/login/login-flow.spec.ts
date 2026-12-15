import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { apiCredentialsInterceptor } from '../../../core/api/api-credentials.interceptor';
import { provideApiClient } from '../../../core/api/provide-api-client';
import { sessionRefreshInterceptor } from '../../../core/auth/session-refresh.interceptor';
import { SessionStore } from '../../../core/auth/session.store';
import { TabCoordinator } from '../../../core/auth/tab-coordinator';
import { API_BASE_URL } from '../../../core/config/api-base-url';
import { me } from '../../../testing/session-fixtures';
import { CHALLENGE_EXPIRED_MESSAGE, LoginFlow, UNEXPECTED_STEP_MESSAGE } from './login-flow';

const API = 'http://api.test';
const UNAUTHORIZED = { status: 401, statusText: 'Unauthorized' };

describe('LoginFlow', () => {
  let http: HttpTestingController;
  let flow: LoginFlow;
  let session: SessionStore;
  let router: Router;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([apiCredentialsInterceptor, sessionRefreshInterceptor])),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
        LoginFlow,
      ],
    });
    http = TestBed.inject(HttpTestingController);
    flow = TestBed.inject(LoginFlow);
    session = TestBed.inject(SessionStore);
    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
  });

  afterEach(() => {
    http.verify();
    session.clear();
  });

  async function respond<T>(
    pending: Promise<T>,
    url: string,
    body: object,
    init?: { status: number; statusText: string },
  ) {
    await Promise.resolve();
    const request = http.expectOne(`${API}${url}`);
    request.flush(body, init);
    await pending.catch(() => undefined);
    return request.request;
  }

  it('con TOTP activo: credenciales → código → sesión e inicio del rol', async () => {
    const posted = vi.spyOn(TestBed.inject(TabCoordinator), 'post');
    const login = await respond(
      flow.submitCredentials(' admin@central.bo ', 'secreta'),
      '/auth/login',
      { status: 'MfaRequired', challengeToken: 'ch-1', me: null },
    );
    expect(login.body).toEqual({ email: 'admin@central.bo', password: 'secreta' });
    expect(login.withCredentials).toBe(true);
    expect(flow.step()).toEqual({ kind: 'mfa', challengeToken: 'ch-1' });

    const verify = await respond(flow.verifyMfa({ code: '123456' }), '/auth/login/mfa', {
      status: 'Authenticated',
      challengeToken: null,
      me: me(),
    });
    expect(verify.body).toEqual({ challengeToken: 'ch-1', code: '123456', recoveryCode: null });
    expect(session.isAuthenticated()).toBe(true);
    expect(posted).toHaveBeenCalledWith({ type: 'login', userId: 'u1' });
    expect(router.navigateByUrl).toHaveBeenCalledWith('/monitoreo');
  });

  it('acepta un código de recuperación y respeta la URL de retorno', async () => {
    flow.setReturnUrl('/flota');
    await respond(flow.submitCredentials('p@mibus.dev', 'x'), '/auth/login', {
      status: 'MfaRequired',
      challengeToken: 'ch-2',
      me: null,
    });
    const verify = await respond(
      flow.verifyMfa({ recoveryCode: 'ABCDE23456' }),
      '/auth/login/mfa',
      {
        status: 'Authenticated',
        challengeToken: null,
        me: me({ role: 'PlatformAdmin', tenant: null }),
      },
    );
    expect(verify.body).toEqual({ challengeToken: 'ch-2', code: null, recoveryCode: 'ABCDE23456' });
    expect(router.navigateByUrl).toHaveBeenCalledWith('/flota');
  });

  it('contraseña temporal → configurar 2FA con QR → códigos de recuperación → sesión', async () => {
    await respond(flow.submitCredentials('nuevo@central.bo', 'temporal'), '/auth/login', {
      status: 'PasswordChangeRequired',
      challengeToken: 'ch-pass',
      me: null,
    });
    expect(flow.step()).toEqual({ kind: 'initial-password', challengeToken: 'ch-pass' });
    expect(flow.email()).toBe('nuevo@central.bo');

    const initial = await respond(
      flow.submitInitialPassword('una-clave-larga'),
      '/auth/password/initial',
      { status: 'MfaSetupRequired', challengeToken: 'ch-setup', me: null },
    );
    expect(initial.body).toEqual({ challengeToken: 'ch-pass', newPassword: 'una-clave-larga' });
    expect(flow.step()).toEqual({ kind: 'mfa-setup', challengeToken: 'ch-setup', setup: null });

    const setup = await respond(flow.loadMfaSetup(), '/auth/mfa/setup', {
      otpauthUri: 'otpauth://totp/MiBus:nuevo?secret=ABCD',
      secret: 'ABCDEFGHIJKLMNOP',
    });
    expect(setup.body).toEqual({ challengeToken: 'ch-setup' });
    expect(flow.step()).toMatchObject({ kind: 'mfa-setup', setup: { secret: 'ABCDEFGHIJKLMNOP' } });

    const codes = ['AAAAA22222', 'BBBBB33333'];
    const confirm = await respond(flow.confirmMfa('654321'), '/auth/mfa/confirm', {
      me: me({ role: 'TenantOperator' }),
      recoveryCodes: codes,
    });
    expect(confirm.body).toEqual({ challengeToken: 'ch-setup', code: '654321' });
    expect(flow.step()).toMatchObject({ kind: 'recovery-codes', codes });
    expect(session.isAuthenticated()).toBe(false);
    expect(flow.hasUnsavedRecoveryCodes()).toBe(true);

    await flow.acknowledgeRecoveryCodes();
    expect(flow.hasUnsavedRecoveryCodes()).toBe(false);
    expect(session.role()).toBe('TenantOperator');
    expect(router.navigateByUrl).toHaveBeenCalledWith('/monitoreo');
  });

  it('si el challenge expiró vuelve a las credenciales con un aviso', async () => {
    await respond(flow.submitCredentials('a@b.bo', 'x'), '/auth/login', {
      status: 'MfaRequired',
      challengeToken: 'ch-old',
      me: null,
    });
    const pending = flow.verifyMfa({ code: '111111' });
    await respond(pending, '/auth/login/mfa', { type: 'invalid-challenge' }, UNAUTHORIZED);

    await expect(pending).resolves.toBeUndefined();
    expect(flow.step()).toEqual({ kind: 'credentials' });
    expect(flow.notice()).toBe(CHALLENGE_EXPIRED_MESSAGE);
    http.expectNone(`${API}/auth/refresh`);
  });

  it('propaga las credenciales incorrectas sin intentar renovar la sesión', async () => {
    const pending = flow.submitCredentials('a@b.bo', 'mala');
    await Promise.resolve();
    http.expectOne(`${API}/auth/login`).flush({ type: 'invalid-credentials' }, UNAUTHORIZED);

    await expect(pending).rejects.toMatchObject({ status: 401 });
    expect(flow.step()).toEqual({ kind: 'credentials' });
    http.expectNone(`${API}/auth/refresh`);
  });

  it('propaga un código TOTP incorrecto y se queda en el paso del código', async () => {
    await respond(flow.submitCredentials('a@b.bo', 'x'), '/auth/login', {
      status: 'MfaRequired',
      challengeToken: 'ch-3',
      me: null,
    });
    const pending = flow.verifyMfa({ code: '000000' });
    await Promise.resolve();
    http.expectOne(`${API}/auth/login/mfa`).flush({ type: 'invalid-credentials' }, UNAUTHORIZED);

    await expect(pending).rejects.toMatchObject({ status: 401 });
    expect(flow.step()).toEqual({ kind: 'mfa', challengeToken: 'ch-3' });
  });

  it('reinicia con un aviso si el backend responde un paso incompleto', async () => {
    await respond(flow.submitCredentials('a@b.bo', 'x'), '/auth/login', {
      status: 'MfaRequired',
      challengeToken: null,
      me: null,
    });
    expect(flow.step()).toEqual({ kind: 'credentials' });
    expect(flow.notice()).toBe(UNEXPECTED_STEP_MESSAGE);
  });
});
