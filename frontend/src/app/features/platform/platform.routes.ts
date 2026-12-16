import { Routes } from '@angular/router';

export const platformRoutes: Routes = [
  {
    path: '',
    title: 'Centrales · MiBus',
    loadComponent: () => import('./tenant-list').then((m) => m.TenantList),
  },
  {
    path: ':id',
    title: 'Central · MiBus',
    loadComponent: () => import('./tenant-detail').then((m) => m.TenantDetail),
  },
];
