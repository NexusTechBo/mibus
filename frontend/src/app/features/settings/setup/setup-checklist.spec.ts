import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { page, providePanelTesting, settle, TEST_API } from '../../../testing/panel-testing';
import { SetupChecklist } from './setup-checklist';

describe('SetupChecklist', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<SetupChecklist>;

  afterEach(() => http.verify());

  function flush(path: string, body: object, check?: (params: URLSearchParams) => void) {
    const request = http.expectOne((req) => req.url === `${TEST_API}${path}`);
    check?.(new URLSearchParams(request.request.params.toString()));
    request.flush(body);
  }

  it('consulta los datos con los endpoints existentes y enlaza cada paso a su sección', async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(SetupChecklist);
    await settle();
    flush('/admin/lines', page([{ id: 'linea-105', code: '105' }], 1, 1, 100), (params) => {
      expect(params.get('active')).toBe('true');
      expect(params.get('pageSize')).toBe('100');
    });
    flush(
      '/admin/routes',
      page([{ lineId: 'linea-105', direction: 'Outbound' }], 1, 1, 100),
      (params) => expect(params.get('status')).toBe('Published'),
    );
    flush('/admin/fares', page([{ lineId: 'linea-105', state: 'Scheduled' }], 1, 1, 100));
    flush('/admin/owners', page([], 0, 1, 1));
    flush('/admin/buses', page([], 0, 1, 1), (params) => {
      expect(params.get('status')).toBe('Active');
      expect(params.get('pageSize')).toBe('1');
    });
    flush('/admin/drivers', page([{}], 4, 1, 1), (params) =>
      expect(params.get('status')).toBe('Active'),
    );
    flush('/admin/users', page([{}], 1, 1, 1));
    await settle();

    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('4 de 6 pasos obligatorios completos');
    const routes = element.querySelector('[data-step="routes"]')!;
    expect(routes.textContent).toContain('Línea 105: falta publicar la vuelta.');
    expect(routes.querySelector('a')?.getAttribute('href')).toBe('/rutas');
    expect(element.querySelector('[data-step="fares"]')!.textContent).toContain('completo');
    expect(element.querySelector('[data-step="buses"] a')?.getAttribute('href')).toBe(
      '/flota/buses',
    );
    expect(element.querySelector('[data-step="users"]')!.textContent).toContain('(opcional)');
  });
});
