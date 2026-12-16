import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { BusResponse } from '../../../api/models/bus-response';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import {
  busResponse,
  dialogElement,
  findButton,
  inputByLabel,
  LINE_105,
  page,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../../testing/panel-testing';
import { BusFormData, BusFormDialog } from './bus-form-dialog';

describe('BusFormDialog', () => {
  let http: HttpTestingController;
  let result: Promise<BusResponse | undefined>;

  async function open(bus: BusResponse | null = null) {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    const dialog = TestBed.inject(Dialog);
    result = dialogResult(
      openPanelDialog<BusResponse, BusFormData, BusFormDialog>(dialog, BusFormDialog, {
        bus,
        defaultLineId: LINE_105.id,
      }),
    );
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/owners`)
      .flush(page([{ id: 'prop-1', fullName: 'Luis Flores', ci: null, busCount: 1 }]));
    await settle();
  }

  function fill() {
    typeInto(inputByLabel('N.º interno', dialogElement()!), '12');
    typeInto(inputByLabel('Placa', dialogElement()!), '1893-HKL');
  }

  afterEach(() => http.verify());

  it('es un diálogo con título accesible y empieza en la línea elegida', async () => {
    await open();
    const dialog = dialogElement()!;
    const title = document.getElementById(dialog.getAttribute('aria-labelledby')!);
    expect(title?.textContent).toContain('Registrar bus');
    expect((inputByLabel('Línea', dialog) as unknown as HTMLSelectElement).value).toBe(LINE_105.id);
  });

  it('registra el bus con los datos del formulario', async () => {
    await open();
    fill();
    typeInto(inputByLabel('Propietario', dialogElement()!), 'prop-1');
    await settle();
    findButton('Guardar bus').click();
    await settle();
    const request = http.expectOne(`${TEST_API}/admin/buses`);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      lineId: LINE_105.id,
      internalNumber: '12',
      plate: '1893-HKL',
      vehicleType: 'Micro',
      capacity: 30,
      ownerId: 'prop-1',
      status: 'Active',
    });
    request.flush(busResponse());
    expect(await result).toEqual(busResponse());
  });

  it('muestra un duplicado en el campo que indica el backend', async () => {
    await open();
    fill();
    findButton('Guardar bus').click();
    await settle();
    http.expectOne(`${TEST_API}/admin/buses`).flush(
      {
        type: 'duplicate',
        title: 'Dato duplicado',
        detail: 'Esta placa ya está registrada.',
        field: 'plate',
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    const plate = inputByLabel('Placa', dialogElement()!);
    expect(plate.getAttribute('aria-invalid')).toBe('true');
    const errorId = plate.getAttribute('aria-describedby')!;
    expect(document.getElementById(errorId)?.textContent).toContain(
      'Esta placa ya está registrada.',
    );
    expect(dialogElement()).not.toBeNull();
  });

  it('muestra una regla de negocio como error del formulario', async () => {
    await open();
    fill();
    findButton('Guardar bus').click();
    await settle();
    http.expectOne(`${TEST_API}/admin/buses`).flush(
      {
        type: 'business-rule',
        title: 'Datos no aceptados',
        detail: 'La placa solo puede tener letras, números y guiones.',
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await settle();
    expect(dialogElement()!.querySelector('[role="alert"]')?.textContent).toContain(
      'La placa solo puede tener letras, números y guiones.',
    );
  });

  it('valida en el navegador antes de enviar', async () => {
    await open();
    findButton('Guardar bus').click();
    await settle();
    http.expectNone(`${TEST_API}/admin/buses`);
    expect(dialogElement()!.textContent).toContain('Ingrese el número interno.');
  });
});
