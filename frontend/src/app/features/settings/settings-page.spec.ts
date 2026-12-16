import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { providePanelTesting } from '../../testing/panel-testing';
import { settingsRoutes } from './settings.routes';

describe('SettingsPage', () => {
  it('redirige a Primeros pasos y muestra la central de solo lectura con sus pestañas', async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    TestBed.inject(Router).resetConfig([{ path: 'configuracion', children: settingsRoutes }]);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/configuracion');
    harness.detectChanges();

    expect(TestBed.inject(Router).url).toBe('/configuracion/primeros-pasos');
    const text = harness.routeNativeElement?.textContent ?? '';
    expect(text).toContain('Central de prueba');
    expect(text).toContain('central-prueba');
    expect(text).toContain('Para cambiar el nombre, contacte al administrador de la plataforma.');
    const tabs = [
      ...document.querySelectorAll('nav[aria-label="Secciones de la configuración"] a'),
    ];
    expect(tabs.map((tab) => tab.textContent?.trim())).toEqual([
      'Primeros pasos',
      'Líneas',
      'Usuarios',
    ]);
    expect(tabs[0].getAttribute('aria-current')).toBe('page');
  });
});
