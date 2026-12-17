import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { bodyText, providePanelTesting } from '../../testing/panel-testing';
import { routesZonesRoutes } from './routes-zones.routes';

describe('Rutas y zonas', () => {
  it('redirige a Recorridos, que sigue pendiente, y ofrece la pestaña Zonas', async () => {
    TestBed.configureTestingModule({
      providers: [
        ...providePanelTesting(),
        provideRouter([{ path: 'rutas', children: routesZonesRoutes }]),
      ],
    });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/rutas');
    expect(TestBed.inject(Router).url).toBe('/rutas/recorridos');
    expect(bodyText()).toContain('Rutas y zonas');
    expect(bodyText()).toContain('llega en la próxima versión del panel');
    const tabs = [...document.querySelectorAll('nav a')].map((link) => [
      link.textContent?.trim(),
      link.getAttribute('href'),
    ]);
    expect(tabs).toEqual([
      ['Recorridos', '/rutas/recorridos'],
      ['Zonas', '/rutas/zonas'],
    ]);
    expect(document.querySelector('nav a[aria-current="page"]')?.textContent?.trim()).toBe(
      'Recorridos',
    );
  });
});
