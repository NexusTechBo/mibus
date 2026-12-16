import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ShiftDetailResponse } from '../../api/models/shift-detail-response';
import { SEARCH_DEBOUNCE_MS } from '../../shared/ui/debounced';
import {
  busResponse,
  dialogElement,
  driverResponse,
  findButton,
  inputByLabel,
  LINE_105,
  LINE_210,
  page,
  providePanelTesting,
  settle,
  shiftDetailResponse,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { openStartShift } from './start-shift-dialog';

describe('StartShiftDialog', () => {
  let http: HttpTestingController;
  let result: Promise<ShiftDetailResponse | undefined>;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    result = openStartShift(TestBed.inject(Dialog), LINE_105.id);
    await settle();
    const buses = http.expectOne((req) => req.url === `${TEST_API}/admin/buses`);
    expect(buses.request.params.get('lineId')).toBe(LINE_105.id);
    expect(buses.request.params.get('status')).toBe('Active');
    expect(buses.request.params.get('pageSize')).toBe('20');
    expect(buses.request.params.has('q')).toBe(false);
    buses.flush(
      page([
        busResponse(),
        busResponse({
          id: 'bus-27',
          internalNumber: '27',
          activeShift: {
            id: 'turno-9',
            driverId: 'chofer-9',
            driverName: 'Juan Mamani',
            direction: 'Outbound',
            startedAt: '2026-12-15T12:00:00Z',
          },
        }),
      ]),
    );
    const drivers = http.expectOne((req) => req.url === `${TEST_API}/admin/drivers`);
    expect(drivers.request.params.get('status')).toBe('Active');
    expect(drivers.request.params.get('pageSize')).toBe('20');
    drivers.flush(
      page(
        [
          driverResponse(),
          driverResponse({
            id: 'chofer-2',
            fullName: 'Ana Vargas',
            licenseExpiresOn: '2020-01-01',
          }),
        ],
        57,
      ),
    );
    await settle();
  });

  afterEach(() => http.verify());

  async function afterDebounce() {
    await new Promise((resolve) => setTimeout(resolve, SEARCH_DEBOUNCE_MS + 50));
    await settle();
  }

  function select(label: string) {
    return inputByLabel(label, dialogElement()!) as unknown as HTMLSelectElement;
  }

  it('deshabilita los buses en turno y los choferes con la licencia vencida', () => {
    const busOption = [...select('Bus').options].find((option) => option.value === 'bus-27')!;
    expect(busOption.disabled).toBe(true);
    expect(busOption.textContent).toContain('en turno con Juan Mamani');
    const driverOption = [...select('Chofer').options].find((o) => o.value === 'chofer-2')!;
    expect(driverOption.disabled).toBe(true);
    expect(driverOption.textContent).toContain('licencia vencida');
  });

  it('abre el turno y devuelve el detalle', async () => {
    typeInto(select('Bus'), 'bus-12');
    typeInto(select('Chofer'), 'chofer-1');
    typeInto(select('Sentido'), 'Inbound');
    await settle();
    findButton('Abrir turno', dialogElement()!).click();
    await settle();
    const request = http.expectOne(`${TEST_API}/admin/shifts`);
    expect(request.request.body).toEqual({
      busId: 'bus-12',
      driverId: 'chofer-1',
      direction: 'Inbound',
    });
    request.flush(shiftDetailResponse());
    expect((await result)?.id).toBe('turno-1');
  });

  it('ubica las reglas del turno en el campo que corresponde', async () => {
    typeInto(select('Bus'), 'bus-12');
    typeInto(select('Chofer'), 'chofer-1');
    await settle();
    findButton('Abrir turno', dialogElement()!).click();
    await settle();
    http.expectOne(`${TEST_API}/admin/shifts`).flush(
      {
        type: 'driver-in-shift',
        title: 'El chofer ya está en turno',
        detail: 'El chofer ya tiene un turno activo. Termínelo antes de iniciar otro.',
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    const driver = select('Chofer');
    expect(driver.getAttribute('aria-invalid')).toBe('true');
    const described = driver
      .getAttribute('aria-describedby')!
      .split(' ')
      .map((id) => document.getElementById(id)?.textContent ?? '')
      .join(' ');
    expect(described).toContain('El chofer ya tiene un turno activo.');
  });

  it('cambiar de línea vuelve a cargar los buses y limpia el bus elegido', async () => {
    typeInto(select('Bus'), 'bus-12');
    await settle();
    typeInto(select('Línea'), LINE_210.id);
    await settle();
    const buses = http.expectOne((req) => req.url === `${TEST_API}/admin/buses`);
    expect(buses.request.params.get('lineId')).toBe(LINE_210.id);
    buses.flush(page([]));
    await settle();
    expect(select('Bus').value).toBe('');
    expect(dialogElement()!.textContent).toContain('La línea no tiene buses en servicio.');
  });

  it('no trae todos los choferes: avisa cuántos hay y busca con q', async () => {
    expect(dialogElement()!.textContent).toContain(
      'Se muestran 2 de 57 choferes. Escriba el nombre o el CI para encontrar otro.',
    );
    typeInto(select('Chofer'), 'chofer-1');
    typeInto(inputByLabel('Buscar chofer', dialogElement()!), 'Rosa');
    await afterDebounce();
    const search = http.expectOne((req) => req.url === `${TEST_API}/admin/drivers`);
    expect(search.request.params.get('q')).toBe('Rosa');
    expect(search.request.params.get('pageSize')).toBe('20');
    search.flush(page([driverResponse({ id: 'chofer-5', fullName: 'Rosa Quispe' })]));
    await settle();
    const values = [...select('Chofer').options].map((option) => option.value);
    expect(values).toContain('chofer-5');
    expect(values).toContain('chofer-1');
    expect(select('Chofer').value).toBe('chofer-1');
  });

  it('busca buses de la línea por interno o placa', async () => {
    typeInto(inputByLabel('Buscar bus', dialogElement()!), '4521');
    await afterDebounce();
    const search = http.expectOne((req) => req.url === `${TEST_API}/admin/buses`);
    expect(search.request.params.get('q')).toBe('4521');
    expect(search.request.params.get('lineId')).toBe(LINE_105.id);
    search.flush(page([]));
    await settle();
    expect(dialogElement()!.textContent).toContain(
      'Ningún bus en servicio coincide con la búsqueda.',
    );
  });
});
