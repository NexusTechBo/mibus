import { Routes } from '@angular/router';

export const shiftsRoutes: Routes = [
  {
    path: '',
    title: 'Turnos · MiBus',
    loadComponent: () => import('./shift-list').then((m) => m.ShiftList),
  },
  {
    path: ':id',
    title: 'Turno · MiBus',
    loadComponent: () => import('./shift-detail').then((m) => m.ShiftDetail),
  },
];
