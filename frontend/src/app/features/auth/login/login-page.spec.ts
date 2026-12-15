import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { apiCredentialsInterceptor } from '../../../core/api/api-credentials.interceptor';
import { provideApiClient } from '../../../core/api/provide-api-client';
import { sessionRefreshInterceptor } from '../../../core/auth/session-refresh.interceptor';
import { SessionStore } from '../../../core/auth/session.store';
import { API_BASE_URL } from '../../../core/config/api-base-url';
import { me } from '../../../testing/session-fixtures';
import { LoginFlow } from './login-flow';
import { LoginPage, SESSION_EXPIRED_MESSAGE } from './login-page';

const API = 'http://api.test';

describe('LoginPage', () => {
  let fixture: ComponentFixture<LoginPage>;
  let http: HttpTestingController;
  let router: Router;
  let session: SessionStore;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([apiCredentialsInterceptor, sessionRefreshInterceptor])),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    session = TestBed.inject(SessionStore);
    vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    fixture = TestBed.createComponent(LoginPage);
    await fixture.whenStable();
  });

  afterEach(() => {
    http.verify();
    session.clear();
  });

  async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }

  const element = () => fixture.nativeElement as HTMLElement;

  function input(label: string): HTMLInputElement {
    const labelElement = [...element().querySelectorAll('label')].find(
      (candidate) => candidate.textContent?.trim() === label,
    );
    const target =
      labelElement && element().querySelector<HTMLInputElement>(`#${labelElement.htmlFor}`);
    if (!target) {
      throw new Error(`No hay campo "${label}"`);
    }
    return target;
  }

  async function type(label: string, value: string): Promise<void> {
    const target = input(label);
    target.value = value;
    target.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  async function submit(): Promise<void> {
    element()
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  it('valida los campos antes de llamar a la API', async () => {
    await submit();
    expect(element().textContent).toContain('Ingrese el correo.');
    expect(element().textContent).toContain('Ingrese la contraseña.');
    expect(input('Correo').getAttribute('aria-invalid')).toBe('true');
    http.expectNone(`${API}/auth/login`);
  });

  it('muestra el error del servidor y luego pasa al código de verificación', async () => {
    await type('Correo', 'admin@central.bo');
    await type('Contraseña', 'mala');
    await submit();
    http
      .expectOne(`${API}/auth/login`)
      .flush(
        { type: 'invalid-credentials', detail: 'Los datos de acceso no son correctos.' },
        { status: 401, statusText: 'Unauthorized' },
      );
    await settle();
    expect(element().querySelector('[role="alert"]')?.textContent).toContain(
      'Los datos de acceso no son correctos.',
    );

    await type('Contraseña', 'buena');
    await submit();
    http
      .expectOne(`${API}/auth/login`)
      .flush({ status: 'MfaRequired', challengeToken: 'ch', me: null });
    await settle();
    expect(element().querySelector('h2')?.textContent).toContain('Verificación en dos pasos');

    await type('Código de verificación', '123 456');
    await submit();
    const verify = http.expectOne(`${API}/auth/login/mfa`);
    expect(verify.request.body).toMatchObject({ code: '123456' });
    verify.flush({ status: 'Authenticated', challengeToken: null, me: me() });
    await settle();
    expect(router.navigateByUrl).toHaveBeenCalledWith('/monitoreo');
  });

  it('avisa antes de salir mientras los códigos de recuperación no se confirmaron', () => {
    const flow = fixture.debugElement.injector.get(LoginFlow);
    const leave = () => {
      const event = new Event('beforeunload', { cancelable: true });
      window.dispatchEvent(event);
      return event.defaultPrevented;
    };
    expect(leave()).toBe(false);

    vi.spyOn(flow, 'hasUnsavedRecoveryCodes').mockReturnValue(true);
    expect(leave()).toBe(true);
  });

  it('muestra el aviso de sesión expirada', async () => {
    fixture.destroy();
    fixture = TestBed.createComponent(LoginPage);
    fixture.componentRef.setInput('motivo', 'expirada');
    await fixture.whenStable();
    expect(element().textContent).toContain(SESSION_EXPIRED_MESSAGE);
  });
});
