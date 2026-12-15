import { Routes } from '@angular/router';
import { SectionPlaceholder } from '../../core/layout/section-placeholder';

export const platformRoutes: Routes = [
  {
    path: '',
    title: 'Centrales · MiBus',
    component: SectionPlaceholder,
    data: {
      heading: 'Centrales',
      description: 'Alta y suspensión de centrales y su administrador inicial.',
    },
  },
];
