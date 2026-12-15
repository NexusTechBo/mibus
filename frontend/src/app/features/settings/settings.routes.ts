import { Routes } from '@angular/router';
import { SectionPlaceholder } from '../../core/layout/section-placeholder';

export const settingsRoutes: Routes = [
  {
    path: '',
    title: 'Configuración · MiBus',
    component: SectionPlaceholder,
    data: {
      heading: 'Configuración',
      description: 'Datos de la central y sus líneas, usuarios y roles, umbrales de alertas.',
    },
  },
];
