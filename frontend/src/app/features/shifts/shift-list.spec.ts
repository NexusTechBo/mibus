import { HttpTestingController } from '@angular/common/http/testing';
import { WritableSignal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { UserRole } from '../../api/models/user-role';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import {
  bodyText,
  busResponse,
  driverDetail,
  findButton,
  inputByLabel,
  LINE_105,
  LINE_210,
  page,
  providePanelTesting,
  queryButton,
  settle,
  shiftSummary,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { ShiftList } from './shift-list';

describe('ShiftList', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<ShiftList>;

  async function render(role: UserRole = 'TenantAdmin', inputs: Record<string, string> = {}) {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ShiftList);
    for (const [name, value] of Object.entries(inputs)) {
      fixture.componentRef.setInput(name, value);
    }
    await settle();
  }

  function expectList() {
    return http.expectOne((req) => req.url === `${TEST_API}/admin/shifts`);
  }

  afterEach(() => http.verify());

  it('filtra por defecto por la línea del selector global', async () => {
    await render();
    const request = expectList();
    expect(request.request.params.get('lineId')).toBe(LINE_105.id);
    expect(request.request.params.get('page')).toBe('1');
    request.flush(page([shiftSummary()]));
    await settle();
    expect(bodyText()).toContain('1 turno en la línea 105');
    const row = fixture.nativeElement.querySelector('tbody tr');
    expect(row.textContent).toContain('Carlos Mamani Quispe');
    expect(row.textContent).toContain('15/12/2026 08:00');
    expect(row.textContent).toContain('ahora de vuelta');
    expect(row.textContent).toContain('En curso');
  });

  it('aplica estado, línea y fechas de La Paz y vuelve a la página 1', async () => {
    await render();
    expectList().flush(page([shiftSummary()], 45));
    await settle();
    const next = [...document.querySelectorAll('button')].find((b) =>
      b.textContent?.includes('Siguiente'),
    )!;
    next.click();
    await settle();
    expect(expectList().request.params.get('page')).toBe('2');

    typeInto(inputByLabel('Estado'), 'ForceClosed');
    typeInto(inputByLabel('Línea'), LINE_210.id);
    typeInto(inputByLabel('Desde'), '2026-12-01');
    typeInto(inputByLabel('Hasta'), '2026-12-15');
    await settle();
    const request = expectList();
    expect(request.request.params.get('status')).toBe('ForceClosed');
    expect(request.request.params.get('lineId')).toBe(LINE_210.id);
    expect(request.request.params.get('from')).toBe('2026-12-01T04:00:00.000Z');
    expect(request.request.params.get('to')).toBe('2026-12-16T04:00:00.000Z');
    expect(request.request.params.get('page')).toBe('1');
    request.flush(page([]));
  });

  it('no consulta con un rango de fechas invertido', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    typeInto(inputByLabel('Desde'), '2026-12-15');
    typeInto(inputByLabel('Hasta'), '2026-12-01');
    await settle();
    http.expectNone((req) => req.url === `${TEST_API}/admin/shifts`);
    expect(bodyText()).toContain('no puede ser anterior');
  });

  it('toma bus y línea de los parámetros de la URL y muestra el filtro del bus', async () => {
    await render('TenantAdmin', { busId: 'bus-12', lineId: '' });
    const request = expectList();
    expect(request.request.params.get('busId')).toBe('bus-12');
    expect(request.request.params.has('lineId')).toBe(false);
    request.flush(page([]));
    http.expectOne(`${TEST_API}/admin/buses/bus-12`).flush(busResponse());
    await settle();
    expect(bodyText()).toContain('Bus 12');
    expect(bodyText()).toContain('Ningún turno coincide con los filtros');
    (document.querySelector('[aria-label="Quitar el filtro Bus 12"]') as HTMLElement).click();
    await settle();
    expect(expectList().request.params.has('busId')).toBe(false);
  });

  it('desde el chofer ve todas las líneas, pero vuelve a seguir al selector global', async () => {
    await render('TenantAdmin', { driverId: 'drv-1', lineId: '' });
    const first = expectList();
    expect(first.request.params.get('driverId')).toBe('drv-1');
    expect(first.request.params.has('lineId')).toBe(false);
    first.flush(page([]));
    http.expectOne(`${TEST_API}/admin/drivers/drv-1`).flush(driverDetail());
    await settle();
    expect(bodyText()).toContain('en todas las líneas');

    findButton('Quitar filtros').click();
    await settle();
    const cleared = expectList();
    expect(cleared.request.params.get('lineId')).toBe(LINE_105.id);
    expect(cleared.request.params.has('driverId')).toBe(false);
    cleared.flush(page([]));
    await settle();

    const selectedLineId = TestBed.inject(LineSelectionStore).selectedLineId as WritableSignal<
      string | null
    >;
    selectedLineId.set(LINE_210.id);
    await settle();
    const followed = expectList();
    expect(followed.request.params.get('lineId')).toBe(LINE_210.id);
    followed.flush(page([]));
  });

  it('un cambio del selector global reemplaza la línea elegida en el filtro', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    typeInto(fixture.nativeElement.querySelectorAll('select')[0], '');
    await settle();
    expect(expectList().request.params.has('lineId')).toBe(false);
    const selectedLineId = TestBed.inject(LineSelectionStore).selectedLineId as WritableSignal<
      string | null
    >;
    selectedLineId.set(LINE_210.id);
    await settle();
    expect(expectList().request.params.get('lineId')).toBe(LINE_210.id);
  });

  it('guía con un estado vacío y deja abrir un turno también al operador', async () => {
    await render('TenantOperator');
    expectList().flush(page([]));
    await settle();
    expect(bodyText()).toContain('Aún no hay turnos en la línea 105');
    expect(queryButton('Abrir turno')).not.toBeNull();
    expect(queryButton('Abrir un turno')).not.toBeNull();
  });
});
