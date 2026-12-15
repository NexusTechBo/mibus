import { Routes } from '@angular/router';
import { SectionPlaceholder } from '../../core/layout/section-placeholder';

export const faresRoutes: Routes = [
  {
    path: '',
    title: 'Tarifas · MiBus',
    component: SectionPlaceholder,
    data: {
      heading: 'Tarifas',
      description: 'Matriz de tramos y categorías: borrador, publicación con vigencia e historial.',
    },
  },
];
