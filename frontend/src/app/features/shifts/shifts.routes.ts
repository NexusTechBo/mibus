import { Routes } from '@angular/router';
import { SectionPlaceholder } from '../../core/layout/section-placeholder';

export const shiftsRoutes: Routes = [
  {
    path: '',
    title: 'Turnos · MiBus',
    component: SectionPlaceholder,
    data: {
      heading: 'Turnos',
      description: 'Asignación de chofer y bus, turnos activos, historial y cierre forzado.',
    },
  },
];
