import { Routes } from '@angular/router';

const devRoutes: Routes =
  typeof ngDevMode === 'undefined' || ngDevMode
    ? [
        {
          path: 'dev/tracking',
          title: 'Seguimiento (desarrollo) · MiBus',
          loadComponent: () =>
            import('./features/dev-tracking/dev-tracking').then((m) => m.DevTracking),
        },
      ]
    : [];

export const routes: Routes = [...devRoutes];
