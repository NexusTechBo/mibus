import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { page, providePanelTesting, TEST_API } from '../../testing/panel-testing';
import { alertsRoutes } from './alerts.routes';

describe('AlertsPage', () => {
  it('redirige a Activas y muestra las pestañas Activas e Historial', async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting('TenantOperator') });
    TestBed.inject(Router).resetConfig([{ path: 'alertas', children: alertsRoutes }]);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/alertas');
    harness.detectChanges();

    expect(TestBed.inject(Router).url).toBe('/alertas/activas');
    const tabs = [...document.querySelectorAll('nav[aria-label="Secciones de las alertas"] a')];
    expect(tabs.map((tab) => tab.textContent?.trim())).toEqual(['Activas', 'Historial']);
    expect(tabs[0].getAttribute('aria-current')).toBe('page');
    const http = TestBed.inject(HttpTestingController);
    http.expectOne((request) => request.url === `${TEST_API}/admin/alerts`).flush(page([]));
    harness.fixture.destroy();
    http.verify();
  });
});
