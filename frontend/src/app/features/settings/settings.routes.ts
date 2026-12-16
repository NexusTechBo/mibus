import { Routes } from '@angular/router';
import { SettingsPage } from './settings-page';

export const settingsRoutes: Routes = [
  {
    path: '',
    component: SettingsPage,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'primeros-pasos' },
      {
        path: 'primeros-pasos',
        title: 'Primeros pasos · MiBus',
        loadComponent: () => import('./setup/setup-checklist').then((m) => m.SetupChecklist),
      },
      {
        path: 'lineas',
        title: 'Líneas · MiBus',
        loadComponent: () => import('./lines/line-list').then((m) => m.LineList),
      },
      {
        path: 'usuarios',
        title: 'Usuarios · MiBus',
        loadComponent: () => import('./users/user-list').then((m) => m.UserList),
      },
    ],
  },
];
