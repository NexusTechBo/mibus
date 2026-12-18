import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { PENDING_CHANGES_MESSAGE } from '../../shared/forms/pending-changes.guard';
import {
  inputByLabel,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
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
      'Alertas',
    ]);
    expect(tabs[0].getAttribute('aria-current')).toBe('page');
  });

  it('pide confirmación antes de salir de los umbrales con cambios sin guardar', async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    const router = TestBed.inject(Router);
    router.resetConfig([{ path: 'configuracion', children: settingsRoutes }]);
    const http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/configuracion/alertas');
    await settle();
    http.expectOne(`${TEST_API}/admin/alert-settings`).flush({
      offRouteEnabled: true,
      offRouteM: 300,
      offRouteMinutes: 3,
      stoppedEnabled: true,
      stoppedMinutes: 10,
      terminalRadiusM: 300,
      noSignalEnabled: true,
      noSignalMinutes: 2,
      version: 0,
    });
    await settle();
    harness.detectChanges();
    typeInto(inputByLabel('Distancia a la ruta', harness.routeNativeElement!), '500');
    await settle();

    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    await router.navigateByUrl('/configuracion/lineas');
    expect(confirm).toHaveBeenCalledWith(PENDING_CHANGES_MESSAGE);
    expect(router.url).toBe('/configuracion/alertas');

    confirm.mockReturnValue(true);
    await router.navigateByUrl('/configuracion/lineas');
    expect(router.url).toBe('/configuracion/lineas');
    confirm.mockRestore();
  });
});
