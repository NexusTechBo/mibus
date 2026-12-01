import { InjectionToken } from '@angular/core';

/**
 * URL base del backend de MiBus (API REST y hubs de SignalR).
 * Es el único lugar donde se define; para otro entorno, sobrescribir el proveedor en `app.config.ts`.
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL', {
  providedIn: 'root',
  factory: () => 'http://localhost:5080',
});
