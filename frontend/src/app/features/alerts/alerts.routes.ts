import { Routes } from '@angular/router';
import { AlertsPage } from './alerts-page';

export const alertsRoutes: Routes = [
  {
    path: '',
    component: AlertsPage,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'activas' },
      {
        path: 'activas',
        title: 'Alertas activas · MiBus',
        loadComponent: () => import('./active-alerts').then((m) => m.ActiveAlerts),
      },
      {
        path: 'historial',
        title: 'Historial de alertas · MiBus',
        loadComponent: () => import('./alert-history').then((m) => m.AlertHistory),
      },
    ],
  },
];
