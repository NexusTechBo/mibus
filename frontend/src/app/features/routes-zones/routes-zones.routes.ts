import { Routes } from '@angular/router';
import { SectionPlaceholder } from '../../core/layout/section-placeholder';

export const routesZonesRoutes: Routes = [
  {
    path: '',
    title: 'Rutas y zonas · MiBus',
    component: SectionPlaceholder,
    data: {
      heading: 'Rutas y zonas',
      description:
        'Editor del recorrido de ida y vuelta, puntos de referencia, zonas tarifarias y versiones.',
    },
  },
];
