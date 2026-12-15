import { Routes } from '@angular/router';

export const monitoringRoutes: Routes = [
  {
    path: '',
    title: 'Monitoreo · MiBus',
    loadComponent: () => import('./monitoring-page').then((m) => m.MonitoringPage),
  },
];
