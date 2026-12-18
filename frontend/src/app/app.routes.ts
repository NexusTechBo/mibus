import { Routes } from '@angular/router';
import { authenticatedGuard, guestGuard, homeRedirectGuard, roleGuard } from './core/auth/guards';
import { PANEL_ROLES } from './core/auth/roles';
import { sectionRoles } from './core/layout/navigation';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Iniciar sesión · MiBus',
    canMatch: [guestGuard],
    loadComponent: () => import('./features/auth/login/login-page').then((m) => m.LoginPage),
  },
  {
    path: 'sin-conexion',
    title: 'Sin conexión · MiBus',
    loadComponent: () => import('./features/errors/offline-page').then((m) => m.OfflinePage),
  },
  {
    path: '403',
    title: 'Sin permiso · MiBus',
    loadComponent: () => import('./features/errors/error-page').then((m) => m.ErrorPage),
    data: {
      code: '403',
      heading: 'No tiene permiso para ver esta sección',
      description:
        'Su rol no incluye esta sección del panel. Si cree que es un error, consulte al administrador de la central.',
    },
  },
  {
    path: '',
    canMatch: [authenticatedGuard],
    loadComponent: () => import('./core/layout/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', canMatch: [homeRedirectGuard], children: [] },
      {
        path: 'monitoreo',
        canMatch: [roleGuard(sectionRoles('monitoreo'))],
        loadChildren: () =>
          import('./features/monitoring/monitoring.routes').then((m) => m.monitoringRoutes),
      },
      {
        path: 'alertas',
        canMatch: [roleGuard(sectionRoles('alertas'))],
        loadChildren: () => import('./features/alerts/alerts.routes').then((m) => m.alertsRoutes),
      },
      {
        path: 'flota',
        canMatch: [roleGuard(sectionRoles('flota'))],
        loadChildren: () => import('./features/fleet/fleet.routes').then((m) => m.fleetRoutes),
      },
      {
        path: 'turnos',
        canMatch: [roleGuard(sectionRoles('turnos'))],
        loadChildren: () => import('./features/shifts/shifts.routes').then((m) => m.shiftsRoutes),
      },
      {
        path: 'rutas',
        canMatch: [roleGuard(sectionRoles('rutas'))],
        loadChildren: () =>
          import('./features/routes-zones/routes-zones.routes').then((m) => m.routesZonesRoutes),
      },
      {
        path: 'tarifas',
        canMatch: [roleGuard(sectionRoles('tarifas'))],
        loadChildren: () => import('./features/fares/fares.routes').then((m) => m.faresRoutes),
      },
      {
        path: 'reportes',
        canMatch: [roleGuard(sectionRoles('reportes'))],
        loadChildren: () =>
          import('./features/reports/reports.routes').then((m) => m.reportsRoutes),
      },
      {
        path: 'configuracion',
        canMatch: [roleGuard(sectionRoles('configuracion'))],
        loadChildren: () =>
          import('./features/settings/settings.routes').then((m) => m.settingsRoutes),
      },
      {
        path: 'plataforma',
        canMatch: [roleGuard(sectionRoles('plataforma'))],
        loadChildren: () =>
          import('./features/platform/platform.routes').then((m) => m.platformRoutes),
      },
      {
        path: 'cuenta',
        title: 'Mi cuenta · MiBus',
        canMatch: [roleGuard(PANEL_ROLES)],
        loadComponent: () => import('./features/account/account-page').then((m) => m.AccountPage),
      },
    ],
  },
  {
    path: '**',
    title: 'Página no encontrada · MiBus',
    loadComponent: () => import('./features/errors/error-page').then((m) => m.ErrorPage),
    data: {
      code: '404',
      heading: 'No encontramos esta página',
      description: 'La dirección no existe o cambió. Revise el enlace o vuelva al inicio.',
    },
  },
];
