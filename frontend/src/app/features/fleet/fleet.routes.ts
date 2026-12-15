import { Routes } from '@angular/router';
import { SectionPlaceholder } from '../../core/layout/section-placeholder';

export const fleetRoutes: Routes = [
  {
    path: '',
    title: 'Flota · MiBus',
    component: SectionPlaceholder,
    data: {
      heading: 'Flota',
      description: 'Buses, choferes y propietarios de la central: registro, fichas y estados.',
    },
  },
];
