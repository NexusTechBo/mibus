import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, Routes } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { UserRole } from '../../api/models/user-role';
import { me } from '../../testing/session-fixtures';
import {
  authenticatedGuard,
  guestGuard,
  homeRedirectGuard,
  roleGuard,
  safeReturnUrl,
} from './guards';
import { PLATFORM_ROLES, TENANT_ADMIN_ROLES, TENANT_STAFF_ROLES } from './roles';
import { SessionStore, SessionUnavailableError, SessionUser } from './session.store';

@Component({ template: 'página' })
class Page {}

const routes: Routes = [
  { path: 'login', canMatch: [guestGuard], component: Page },
  { path: '403', component: Page },
  { path: 'sin-conexion', component: Page },
  {
    path: '',
    canMatch: [authenticatedGuard],
    children: [
      { path: '', pathMatch: 'full', canMatch: [homeRedirectGuard], children: [] },
      { path: 'monitoreo', canMatch: [roleGuard(TENANT_STAFF_ROLES)], component: Page },
      { path: 'rutas', canMatch: [roleGuard(TENANT_ADMIN_ROLES)], component: Page },
      { path: 'plataforma', canMatch: [roleGuard(PLATFORM_ROLES)], component: Page },
    ],
  },
  { path: '**', component: Page },
];

describe('guards por rol', () => {
  let user: SessionUser | null;
  let serverDown: boolean;
  let harness: RouterTestingHarness | null;

  async function navigate(url: string): Promise<string> {
    harness ??= await RouterTestingHarness.create();
    await harness.navigateByUrl(url);
    return TestBed.inject(Router).url;
  }

  function signIn(role: UserRole | null): void {
    user =
      role === null
        ? null
        : { ...me({ role, tenant: role === 'PlatformAdmin' ? null : me().tenant }) };
  }

  beforeEach(() => {
    user = null;
    serverDown = false;
    harness = null;
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        {
          provide: SessionStore,
          useValue: {
            ensureLoaded: () =>
              serverDown
                ? Promise.reject(new SessionUnavailableError(null))
                : Promise.resolve(user),
          },
        },
      ],
    });
  });

  it('sin sesión manda a /login con la URL de retorno', async () => {
    signIn(null);
    expect(await navigate('/monitoreo')).toBe('/login?returnUrl=%2Fmonitoreo');
    expect(await navigate('/')).toBe('/login');
  });

  it('conserva los parámetros de la URL de retorno', async () => {
    signIn(null);
    expect(await navigate('/rutas?linea=l1&vista=mapa')).toBe(
      '/login?returnUrl=%2Frutas%3Flinea%3Dl1%26vista%3Dmapa',
    );
  });

  it('si el servidor no responde manda a la página sin conexión, no al login', async () => {
    serverDown = true;
    expect(await navigate('/monitoreo?linea=l1')).toBe(
      '/sin-conexion?returnUrl=%2Fmonitoreo%3Flinea%3Dl1',
    );
    expect(await navigate('/login')).toBe('/login');
  });

  it('el PlatformAdmin entra a /plataforma y no a las secciones de la central', async () => {
    signIn('PlatformAdmin');
    expect(await navigate('/')).toBe('/plataforma');
    expect(await navigate('/plataforma')).toBe('/plataforma');
    expect(await navigate('/monitoreo')).toBe('/403');
  });

  it('el TenantAdmin entra a /monitoreo y a las secciones de administración', async () => {
    signIn('TenantAdmin');
    expect(await navigate('/')).toBe('/monitoreo');
    expect(await navigate('/rutas')).toBe('/rutas');
    expect(await navigate('/plataforma')).toBe('/403');
  });

  it('el operador entra al monitoreo pero no a rutas', async () => {
    signIn('TenantOperator');
    expect(await navigate('/')).toBe('/monitoreo');
    expect(await navigate('/monitoreo')).toBe('/monitoreo');
    expect(await navigate('/rutas')).toBe('/403');
  });

  it('con sesión, /login lleva al inicio del rol', async () => {
    signIn('TenantOperator');
    expect(await navigate('/login')).toBe('/monitoreo');
    signIn(null);
    expect(await navigate('/login')).toBe('/login');
  });

  it('una ruta desconocida con sesión cae en la página 404', async () => {
    signIn('TenantAdmin');
    expect(await navigate('/no-existe')).toBe('/no-existe');
  });

  it('solo acepta URL de retorno internas', () => {
    expect(safeReturnUrl('/flota')).toBe('/flota');
    expect(safeReturnUrl('//evil.example')).toBeNull();
    expect(safeReturnUrl('https://evil.example')).toBeNull();
    expect(safeReturnUrl('/login?x=1')).toBeNull();
    expect(safeReturnUrl('/sin-conexion')).toBeNull();
    expect(safeReturnUrl(undefined)).toBeNull();
  });
});
