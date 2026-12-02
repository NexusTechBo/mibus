import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthService } from '../../api/services/auth.service';
import { API_BASE_URL } from '../config/api-base-url';
import { apiCredentialsInterceptor } from './api-credentials.interceptor';
import { provideApiClient } from './provide-api-client';

describe('Cliente de la API generado', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([apiCredentialsInterceptor])),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: 'http://api.test' },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('arma la URL de login sobre API_BASE_URL y envía credenciales', () => {
    TestBed.inject(AuthService)
      .login({ body: { email: 'admin@central.bo', password: 'secreta' } })
      .subscribe();

    const request = http.expectOne('http://api.test/auth/login');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ email: 'admin@central.bo', password: 'secreta' });
    expect(request.request.withCredentials).toBe(true);
    request.flush({});
  });

  it('consulta la sesión actual con credenciales', () => {
    TestBed.inject(AuthService).getMe().subscribe();

    const request = http.expectOne('http://api.test/auth/me');
    expect(request.request.method).toBe('GET');
    expect(request.request.withCredentials).toBe(true);
    request.flush({});
  });

  it('no envía credenciales a otros orígenes', () => {
    TestBed.inject(HttpClient).get('http://api.test.example.com/tiles').subscribe();

    const request = http.expectOne('http://api.test.example.com/tiles');
    expect(request.request.withCredentials).toBe(false);
    request.flush({});
  });
});
