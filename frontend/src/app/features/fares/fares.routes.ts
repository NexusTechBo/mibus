import { Routes } from '@angular/router';
import { pendingChangesGuard } from '../../shared/forms/pending-changes.guard';

export const faresRoutes: Routes = [
  {
    path: '',
    title: 'Tarifas · MiBus',
    loadComponent: () => import('./fare-overview').then((m) => m.FareOverview),
  },
  {
    path: ':id',
    title: 'Tarifa · MiBus',
    canDeactivate: [pendingChangesGuard],
    loadComponent: () => import('./fare-table-page').then((m) => m.FareTablePage),
  },
];
