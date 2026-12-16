import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { UserRole } from '../../../api/models/user-role';
import {
  bodyText,
  dialogElement,
  driverDetail,
  findButton,
  inputByLabel,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  typeInto,
} from '../../../testing/panel-testing';
import { DriverDetail } from './driver-detail';

const CONFLICT = {
  type: 'concurrency-conflict',
  title: 'Conflicto',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};
const CONFLICT_STATUS = { status: 409, statusText: 'Conflict' };

describe('DriverDetail', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<DriverDetail>;

  async function render(role: UserRole = 'TenantAdmin', driver = driverDetail()) {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(DriverDetail);
    fixture.componentRef.setInput('id', driver.id);
    await settle();
    http.expectOne(`${TEST_API}/admin/drivers/${driver.id}`).flush(driver);
    await settle();
  }

  afterEach(() => http.verify());

  it('restablece el PIN tras confirmar y lo muestra una sola vez', async () => {
    await render();
    findButton('Restablecer PIN').click();
    await settle();
    expect(dialogElement()!.textContent).toContain('se cerrarán las sesiones abiertas');
    findButton('Restablecer PIN', dialogElement()!).click();
    await settle();
    const reset = http.expectOne(`${TEST_API}/admin/drivers/chofer-1/pin/reset`);
    expect(reset.request.method).toBe('POST');
    reset.flush({ pin: '908172' });
    await settle();
    await settle();
    http.expectOne(`${TEST_API}/admin/drivers/chofer-1`).flush(driverDetail({ version: 2 }));
    await settle();
    expect(dialogElement()!.textContent).toContain('PIN restablecido');
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe('908172');
    findButton('Listo, ya lo anoté').click();
    await settle();
    await settle();
    expect(bodyText()).not.toContain('908172');
    expect(bodyText()).toContain('PIN restablecido.');
  });

  it('desvincula el celular y vuelve a cargar al chofer', async () => {
    await render();
    findButton('Desvincular celular').click();
    await settle();
    findButton('Desvincular', dialogElement()!).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/drivers/chofer-1/device/unlink`)
      .flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    await settle();
    http.expectOne(`${TEST_API}/admin/drivers/chofer-1`).flush(driverDetail({ device: null }));
    await settle();
    expect(bodyText()).toContain('Celular desvinculado.');
    expect(queryButton('Desvincular celular')).toBeNull();
  });

  it('suspende con el resto de los datos sin cambios', async () => {
    await render();
    findButton('Suspender').click();
    await settle();
    expect(dialogElement()!.textContent).toContain('su turno activo');
    findButton('Suspender', dialogElement()!).click();
    await settle();
    const update = http.expectOne(`${TEST_API}/admin/drivers/chofer-1`);
    expect(update.request.method).toBe('PUT');
    expect(update.request.body).toEqual({
      fullName: 'Carlos Mamani Quispe',
      ci: '7000001',
      phone: '70000001',
      licenseNumber: 'L-1',
      licenseCategory: 'B',
      licenseExpiresOn: '2028-01-01',
      status: 'Suspended',
      version: 1,
    });
    update.flush(driverDetail({ status: 'Suspended' }));
    await settle();
    await settle();
    expect(bodyText()).toContain('Chofer suspendido.');
    expect(queryButton('Reactivar')).not.toBeNull();
  });

  it('muestra en la confirmación el error del backend sin cerrarla', async () => {
    await render();
    findButton('Restablecer PIN').click();
    await settle();
    findButton('Restablecer PIN', dialogElement()!).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/drivers/chofer-1/pin/reset`)
      .flush(null, { status: 403, statusText: 'Forbidden' });
    await settle();
    expect(dialogElement()!.querySelector('[role="alert"]')?.textContent).toContain(
      'Su rol no permite realizar esta acción.',
    );
  });

  it('con una versión vieja ofrece volver a cargar y luego envía la versión nueva', async () => {
    await render();
    findButton('Suspender').click();
    await settle();
    findButton('Suspender', dialogElement()!).click();
    await settle();
    http.expectOne(`${TEST_API}/admin/drivers/chofer-1`).flush(CONFLICT, CONFLICT_STATUS);
    await settle();
    const confirm = dialogElement()!;
    expect(confirm.textContent).toContain('Otro usuario modificó este registro.');
    findButton('Volver a cargar', confirm).click();
    await settle();
    expect(dialogElement()).toBeNull();
    http
      .expectOne(`${TEST_API}/admin/drivers/chofer-1`)
      .flush(driverDetail({ version: 7, phone: '70000009' }));
    await settle();
    expect(bodyText()).toContain('Se cargaron los datos actuales.');
    expect(bodyText()).toContain('70000009');

    findButton('Suspender').click();
    await settle();
    findButton('Suspender', dialogElement()!).click();
    await settle();
    const retry = http.expectOne(`${TEST_API}/admin/drivers/chofer-1`);
    expect(retry.request.body.version).toBe(7);
    expect(retry.request.body.phone).toBe('70000009');
    retry.flush(driverDetail({ status: 'Suspended', version: 8 }));
    await settle();
    await settle();
    expect(bodyText()).toContain('Chofer suspendido.');
  });

  it('editar con una versión vieja no cierra el formulario y conserva lo escrito al recargar', async () => {
    await render();
    findButton('Editar').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), 'Carlos Mamani Q.');
    await settle();
    findButton('Guardar chofer', form).click();
    await settle();
    const first = http.expectOne(`${TEST_API}/admin/drivers/chofer-1`);
    expect(first.request.body.version).toBe(1);
    first.flush(CONFLICT, CONFLICT_STATUS);
    await settle();
    expect(dialogElement()!.textContent).toContain('Otro usuario modificó este registro.');

    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/drivers/chofer-1`)
      .flush(driverDetail({ version: 5, phone: '70000009' }));
    await settle();
    const reloaded = dialogElement()!;
    expect(reloaded.textContent).toContain('Se conservaron los campos que usted cambió');
    expect(inputByLabel('Nombre completo', reloaded).value).toBe('Carlos Mamani Q.');
    expect(inputByLabel('Teléfono', reloaded).value).toBe('70000009');

    findButton('Guardar chofer', reloaded).click();
    await settle();
    const second = http.expectOne(`${TEST_API}/admin/drivers/chofer-1`);
    expect(second.request.body).toEqual(
      expect.objectContaining({ fullName: 'Carlos Mamani Q.', phone: '70000009', version: 5 }),
    );
    second.flush(driverDetail({ fullName: 'Carlos Mamani Q.', version: 6 }));
    await settle();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).toContain('Cambios guardados.');
  });

  it('el operador ve la ficha sin acciones', async () => {
    await render('TenantOperator');
    expect(bodyText()).toContain('Carlos Mamani Quispe');
    expect(bodyText()).toContain('Pixel 8');
    for (const label of ['Editar', 'Restablecer PIN', 'Desvincular celular', 'Suspender']) {
      expect(queryButton(label)).toBeNull();
    }
  });

  it('avisa que la licencia está vencida', async () => {
    await render('TenantAdmin', driverDetail({ licenseExpiresOn: '2020-01-01' }));
    expect(bodyText()).toContain('La licencia venció el 01/01/2020');
  });
});
