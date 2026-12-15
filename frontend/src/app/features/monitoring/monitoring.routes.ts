import { Routes } from '@angular/router';
import { SectionPlaceholder } from '../../core/layout/section-placeholder';

export const monitoringRoutes: Routes = [
  {
    path: '',
    title: 'Monitoreo · MiBus',
    component: SectionPlaceholder,
    data: {
      heading: 'Monitoreo',
      description:
        'Mapa en vivo de los buses de la línea, indicadores del día, alertas y lista de buses.',
    },
  },
];
