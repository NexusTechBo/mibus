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
        loadComponent: () =>
          import('./route-editor-placeholder').then((m) => m.RouteEditorPlaceholder),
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
