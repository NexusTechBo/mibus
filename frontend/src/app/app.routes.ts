import { Routes } from '@angular/router';

/**
 * Herramientas de desarrollo. `ngDevMode` es `false` en el build de producción, así que el
 * compilador elimina estas rutas y su chunk perezoso; en `ng serve` y en las pruebas sí existen.
 */
const devRoutes: Routes =
  typeof ngDevMode === 'undefined' || ngDevMode
    ? [
        {
          // PoC de tiempo real (Hito 1).
          path: 'dev/tracking',
          title: 'Seguimiento (desarrollo) · MiBus',
          loadComponent: () =>
            import('./features/dev-tracking/dev-tracking').then((m) => m.DevTracking),
        },
      ]
    : [];

export const routes: Routes = [...devRoutes];
