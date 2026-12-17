import { Routes } from '@angular/router';
import { pendingChangesGuard } from '../../shared/forms/pending-changes.guard';
import { RoutesZonesPage } from './routes-zones-page';

export const routesZonesRoutes: Routes = [
  {
    path: '',
    component: RoutesZonesPage,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'recorridos' },
      {
        path: 'recorridos',
        title: 'Recorridos · MiBus',
        loadComponent: () => import('./routes/route-overview').then((m) => m.RouteOverview),
      },
      {
        path: 'recorridos/nueva',
        title: 'Nuevo recorrido · MiBus',
        canDeactivate: [pendingChangesGuard],
        loadComponent: () => import('./routes/route-page').then((m) => m.RoutePage),
      },
      {
        path: 'recorridos/:id',
        title: 'Recorrido · MiBus',
        canDeactivate: [pendingChangesGuard],
        loadComponent: () => import('./routes/route-page').then((m) => m.RoutePage),
      },
      {
        path: 'zonas',
        title: 'Zonas tarifarias · MiBus',
        canDeactivate: [pendingChangesGuard],
        loadComponent: () => import('./zones/zones-page').then((m) => m.ZonesPage),
      },
    ],
  },
];
