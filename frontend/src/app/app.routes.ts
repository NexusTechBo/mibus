import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    // Herramienta de desarrollo de la PoC de tiempo real (Hito 1).
    path: 'dev/tracking',
    title: 'Seguimiento (desarrollo) · MiBus',
    loadComponent: () => import('./features/dev-tracking/dev-tracking').then((m) => m.DevTracking),
  },
];
