import { Routes } from '@angular/router';
import { FleetPage } from './fleet-page';

export const fleetRoutes: Routes = [
  {
    path: '',
    component: FleetPage,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'buses' },
      {
        path: 'buses',
        title: 'Buses · MiBus',
        loadComponent: () => import('./buses/bus-list').then((m) => m.BusList),
      },
      {
        path: 'buses/:id',
        title: 'Bus · MiBus',
        loadComponent: () => import('./buses/bus-detail').then((m) => m.BusDetail),
      },
      {
        path: 'choferes',
        title: 'Choferes · MiBus',
        loadComponent: () => import('./drivers/driver-list').then((m) => m.DriverList),
      },
      {
        path: 'choferes/:id',
        title: 'Chofer · MiBus',
        loadComponent: () => import('./drivers/driver-detail').then((m) => m.DriverDetail),
      },
      {
        path: 'propietarios',
        title: 'Propietarios · MiBus',
        loadComponent: () => import('./owners/owner-list').then((m) => m.OwnerList),
      },
      {
        path: 'propietarios/:id',
        title: 'Propietario · MiBus',
        loadComponent: () => import('./owners/owner-detail').then((m) => m.OwnerDetail),
      },
    ],
  },
];
