import { Routes } from '@angular/router';

export const reportsRoutes: Routes = [
  {
    path: '',
    title: 'Reportes · MiBus',
    loadComponent: () => import('./reports-page').then((m) => m.ReportsPage),
  },
];
