import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BusResponse } from '../../../api/models/bus-response';
import { UserRole } from '../../../api/models/user-role';
import {
  bodyText,
  busResponse,
  dialogElement,
  findButton,
  inputByLabel,
  page,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  typeInto,
} from '../../../testing/panel-testing';
import { BusDetail } from './bus-detail';

const ACTIVE_SHIFT = {
  id: 'turno-9',
  driverId: 'chofer-9',
  driverName: 'Juan Mamani',
  direction: 'Outbound' as const,
  startedAt: '2026-12-15T12:00:00Z',
};

const CONFLICT = {
  type: 'concurrency-conflict',
  title: 'Conflicto',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};
const CONFLICT_STATUS = { status: 409, statusText: 'Conflict' };

describe('BusDetail', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<BusDetail>;

  async function render(bus: BusResponse = busResponse(), role: UserRole = 'TenantAdmin') {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(BusDetail);
    fixture.componentRef.setInput('id', bus.id);
    await settle();
    http.expectOne(`${TEST_API}/admin/buses/${bus.id}`).flush(bus);
    await settle();
  }

  function expectUpdate() {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/admin/buses/bus-12` && req.method === 'PUT',
    );
  }

  afterEach(() => http.verify());

  it('enviar a taller avisa que se cerrará el turno activo y manda el bus completo', async () => {
    await render(busResponse({ activeShift: ACTIVE_SHIFT }));
    expect(bodyText()).toContain('Juan Mamani');
    findButton('Enviar a taller').click();
    await settle();
    const confirm = dialogElement()!;
    expect(confirm.textContent).toContain('¿Enviar el bus 12 a taller?');
    expect(confirm.textContent).toContain('Su turno activo con Juan Mamani se cerrará.');
    findButton('Enviar a taller', confirm).click();
    await settle();
    const update = expectUpdate();
    expect(update.request.body).toEqual({
      lineId: busResponse().lineId,
      plate: '1893HKL',
      internalNumber: '12',
      vehicleType: 'Micro',
      capacity: 30,
      ownerId: 'prop-1',
      status: 'Workshop',
      version: 1,
    });
    update.flush(busResponse({ status: 'Workshop' }));
    await settle();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).toContain('Bus 12 enviado a taller.');
    expect(bodyText()).toContain('Sin turno');
    expect(queryButton('Volver a servicio')).not.toBeNull();
    expect(queryButton('Enviar a taller')).toBeNull();
  });

  it('sin turno activo no menciona el cierre del turno', async () => {
    await render();
    findButton('Enviar a taller').click();
    await settle();
    expect(dialogElement()!.textContent).not.toContain('se cerrará');
    findButton('Cancelar', dialogElement()!).click();
    await settle();
    expect(dialogElement()).toBeNull();
  });

  it('vuelve a poner en servicio un bus en taller', async () => {
    await render(busResponse({ status: 'Workshop' }));
    findButton('Volver a servicio').click();
    await settle();
    findButton('Volver a servicio', dialogElement()!).click();
    await settle();
    const update = expectUpdate();
    expect(update.request.body.status).toBe('Active');
    update.flush(busResponse());
    await settle();
    await settle();
    expect(bodyText()).toContain('Bus 12 de vuelta en servicio.');
  });

  it('dar de baja es definitivo y deja el bus sin acciones', async () => {
    await render(busResponse({ activeShift: ACTIVE_SHIFT }));
    findButton('Dar de baja').click();
    await settle();
    const confirm = dialogElement()!;
    expect(confirm.textContent).toContain('La baja es definitiva');
    expect(confirm.textContent).toContain('Su turno activo con Juan Mamani se cerrará.');
    findButton('Dar de baja', confirm).click();
    await settle();
    const update = expectUpdate();
    expect(update.request.body.status).toBe('Retired');
    update.flush(busResponse({ status: 'Retired' }));
    await settle();
    await settle();
    expect(bodyText()).toContain('Bus 12 dado de baja.');
    expect(bodyText()).toContain('El bus está dado de baja');
    expect(queryButton('Editar')).toBeNull();
    expect(queryButton('Dar de baja')).toBeNull();
  });

  it('muestra el error del backend en la confirmación sin cerrarla', async () => {
    await render();
    findButton('Enviar a taller').click();
    await settle();
    findButton('Enviar a taller', dialogElement()!).click();
    await settle();
    expectUpdate().flush(
      { type: 'business-rule', detail: 'El bus no se puede modificar.' },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await settle();
    expect(dialogElement()!.textContent).toContain('El bus no se puede modificar.');
  });

  it('un cambio de estado con versión vieja ofrece volver a cargar el bus', async () => {
    await render();
    findButton('Enviar a taller').click();
    await settle();
    findButton('Enviar a taller', dialogElement()!).click();
    await settle();
    expectUpdate().flush(CONFLICT, CONFLICT_STATUS);
    await settle();
    expect(dialogElement()!.textContent).toContain('Otro usuario modificó este registro.');
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    expect(dialogElement()).toBeNull();
    http
      .expectOne(`${TEST_API}/admin/buses/bus-12`)
      .flush(busResponse({ version: 4, status: 'Workshop' }));
    await settle();
    expect(bodyText()).toContain('Se cargaron los datos actuales.');
    expect(queryButton('Volver a servicio')).not.toBeNull();
    findButton('Volver a servicio').click();
    await settle();
    findButton('Volver a servicio', dialogElement()!).click();
    await settle();
    const retry = expectUpdate();
    expect(retry.request.body).toEqual(expect.objectContaining({ status: 'Active', version: 4 }));
    retry.flush(busResponse({ version: 5 }));
    await settle();
  });

  it('editar con versión vieja deja el formulario abierto y combina lo escrito con lo actual', async () => {
    await render();
    findButton('Editar').click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/owners`)
      .flush(
        page([
          {
            id: 'prop-1',
            fullName: 'Luis Flores',
            ci: null,
            phone: null,
            busCount: 1,
            createdAt: '',
            updatedAt: '',
            version: 1,
          },
        ]),
      );
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Placa', form), '2000ABC');
    await settle();
    findButton('Guardar bus', form).click();
    await settle();
    expectUpdate().flush(CONFLICT, CONFLICT_STATUS);
    await settle();
    expect(dialogElement()!.textContent).toContain('Otro usuario modificó este registro.');
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/buses/bus-12`)
      .flush(busResponse({ version: 3, capacity: 35 }));
    await settle();
    const reloaded = dialogElement()!;
    expect(inputByLabel('Placa', reloaded).value).toBe('2000ABC');
    expect(inputByLabel('Capacidad (pasajeros)', reloaded).value).toBe('35');
    findButton('Guardar bus', reloaded).click();
    await settle();
    const retry = expectUpdate();
    expect(retry.request.body).toEqual(
      expect.objectContaining({ plate: '2000ABC', capacity: 35, version: 3 }),
    );
    retry.flush(busResponse({ plate: '2000ABC', capacity: 35, version: 4 }));
    await settle();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).toContain('Cambios guardados.');
  });

  it('el operador ve el bus pero no puede cambiar su estado', async () => {
    await render(busResponse(), 'TenantOperator');
    expect(bodyText()).toContain('Bus 12');
    expect(queryButton('Editar')).toBeNull();
    expect(queryButton('Enviar a taller')).toBeNull();
    expect(queryButton('Dar de baja')).toBeNull();
  });
});
