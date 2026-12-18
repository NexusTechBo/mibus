import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { UserRole } from '../../../api/models/user-role';
import {
  bodyText,
  busPage,
  busResponse,
  findButton,
  inputByLabel,
  LINE_105,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  todayReport,
  typeInto,
} from '../../../testing/panel-testing';
import { BusList } from './bus-list';

describe('BusList', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<BusList>;

  async function render(role: UserRole = 'TenantAdmin') {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(BusList);
    await settle();
  }

  function expectList() {
    return http.expectOne((req) => req.url === `${TEST_API}/admin/buses`);
  }

  function expectToday() {
    return http.expectOne((req) => req.url === `${TEST_API}/admin/reports/today`);
  }

  afterEach(() => {
    for (const request of http.match((req) => req.url === `${TEST_API}/admin/reports/today`)) {
      request.flush(todayReport({ byBus: [] }));
    }
    http.verify();
  });

  it('pide los buses de la línea elegida en el selector global', async () => {
    await render();
    const request = expectList();
    expect(request.request.params.get('lineId')).toBe(LINE_105.id);
    expect(request.request.params.get('page')).toBe('1');
    expect(request.request.params.has('status')).toBe(false);
    request.flush(busPage([]));
  });

  it('muestra el chofer de turno con activeShift y "Sin turno" sin él', async () => {
    await render();
    expectList().flush(
      busPage([
        busResponse({
          activeShift: {
            id: 'turno-1',
            driverId: 'chofer-1',
            driverName: 'Rosa Quispe',
            direction: 'Inbound',
            startedAt: '2026-12-15T12:05:00Z',
          },
        }),
        busResponse({ id: 'bus-15', internalNumber: '15', plate: '2204RCV', status: 'Workshop' }),
      ]),
    );
    await settle();
    const rows = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rows[0].textContent).toContain('Rosa Quispe');
    expect(rows[0].textContent).toContain('Vuelta · desde 08:05');
    expect(rows[1].textContent).toContain('Sin turno');
    expect(rows[1].textContent).toContain('En taller');
  });

  it('guía con un estado vacío y el botón para registrar el primero', async () => {
    await render();
    expectList().flush(busPage([]));
    await settle();
    expect(bodyText()).toContain('Aún no hay buses en la línea 105');
    expect(queryButton('Registrar el primer bus')).not.toBeNull();
  });

  it('distingue la búsqueda sin resultados y permite quitar los filtros', async () => {
    await render();
    expectList().flush(busPage([busResponse()]));
    await settle();
    typeInto(inputByLabel('Estado'), 'Retired');
    await settle();
    const filtered = expectList();
    expect(filtered.request.params.get('status')).toBe('Retired');
    filtered.flush(busPage([]));
    await settle();
    expect(bodyText()).toContain('Ningún bus coincide con los filtros');
    findButton('Quitar filtros').click();
    await settle();
    expect(expectList().request.params.has('status')).toBe(false);
  });

  it('el operador solo ve la lista, sin botones para registrar', async () => {
    await render('TenantOperator');
    expectList().flush(busPage([]));
    await settle();
    expect(queryButton('Registrar bus')).toBeNull();
    expect(queryButton('Registrar el primer bus')).toBeNull();
    expect(bodyText()).toContain('El administrador de la central registra los buses.');
  });

  it('muestra las vueltas de hoy de cada bus con las pendientes de medir', async () => {
    await render('TenantOperator');
    const today = expectToday();
    expect(today.request.params.get('lineId')).toBe(LINE_105.id);
    today.flush(
      todayReport({
        byBus: [{ busId: 'bus-12', completedTrips: 4, incompleteTrips: 1, pendingTrips: 1 }],
      }),
    );
    expectList().flush(
      busPage([
        busResponse(),
        busResponse({ id: 'bus-15', internalNumber: '15', plate: '2204RCV' }),
      ]),
    );
    await settle();
    const headers = [...fixture.nativeElement.querySelectorAll('thead th')].map((th: Element) =>
      th.textContent?.trim(),
    );
    expect(headers).toContain('Vueltas hoy');
    const cells = [...fixture.nativeElement.querySelectorAll('tbody tr')].map((row: Element) =>
      [...row.children[5].children].map((part) => part.textContent?.trim()),
    );
    expect(cells).toEqual([['4', '1 incompleta · 1 en curso o por medir'], ['0']]);
  });

  it('sin el reporte de hoy muestra una raya y con "Todas las líneas" lo pide para la central', async () => {
    await render();
    expectToday().flush(null, { status: 500, statusText: 'Error' });
    expectList().flush(busPage([busResponse()]));
    await settle();
    expect(fixture.nativeElement.querySelector('tbody tr').children[5].textContent.trim()).toBe(
      '—',
    );

    typeInto(inputByLabel('Línea'), '');
    await settle();
    expect(expectToday().request.params.has('lineId')).toBe(false);
    expectList().flush(busPage([busResponse()]));
  });
});
