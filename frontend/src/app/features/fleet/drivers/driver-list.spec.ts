import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { UserRole } from '../../../api/models/user-role';
import { laPazToday } from '../../../shared/format/date-time';
import {
  bodyText,
  clickBackdrop,
  dialogElement,
  driverDetail,
  driverResponse,
  findButton,
  inputByLabel,
  page,
  pressEscape,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  typeInto,
} from '../../../testing/panel-testing';
import { DriverList } from './driver-list';

describe('DriverList', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<DriverList>;

  async function render(role: UserRole = 'TenantAdmin') {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(DriverList);
    await settle();
  }

  function expectList() {
    return http.expectOne((req) => req.url === `${TEST_API}/admin/drivers` && req.method === 'GET');
  }

  afterEach(() => http.verify());

  it('filtra las licencias vencidas o por vencer con licenseExpiresWithinDays', async () => {
    await render();
    expect(expectList().request.params.has('licenseExpiresWithinDays')).toBe(false);
    const checkbox = inputByLabel('Licencias vencidas o por vencer');
    checkbox.checked = true;
    checkbox.dispatchEvent(new Event('change'));
    await settle();
    const request = expectList();
    expect(request.request.params.get('licenseExpiresWithinDays')).toBe('30');
    request.flush(page([]));
    await settle();
    expect(bodyText()).toContain('Ninguna licencia vence en los próximos 30 días');
  });

  it('marca las licencias vencidas y las que vencen pronto', async () => {
    await render();
    const today = laPazToday();
    const inDays = (days: number) =>
      new Date(Date.parse(`${today}T00:00:00Z`) + days * 86400000).toISOString().slice(0, 10);
    expectList().flush(
      page([
        driverResponse({ id: 'a', licenseExpiresOn: inDays(-1) }),
        driverResponse({ id: 'b', licenseExpiresOn: inDays(10) }),
        driverResponse({ id: 'c', licenseExpiresOn: inDays(90), hasDevice: false }),
      ]),
    );
    await settle();
    const rows = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rows[0].textContent).toContain('Vencida');
    expect(rows[1].textContent).toContain('Vence en 10 días');
    expect(rows[2].textContent).not.toContain('Vence en');
    expect(rows[2].textContent).toContain('Sin vincular');
  });

  it('muestra el PIN una sola vez al registrar y no queda nada al cerrarlo', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar chofer').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), 'Rosa Quispe');
    typeInto(inputByLabel('CI', form), '7000003');
    typeInto(inputByLabel('Teléfono', form), '70000003');
    typeInto(inputByLabel('N.º de licencia', form), 'L-3');
    typeInto(inputByLabel('Categoría', form), 'B');
    typeInto(inputByLabel('Vencimiento de la licencia', form), '2028-05-31');
    await settle();
    findButton('Guardar chofer').click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/drivers` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({
      fullName: 'Rosa Quispe',
      ci: '7000003',
      phone: '70000003',
      licenseNumber: 'L-3',
      licenseCategory: 'B',
      licenseExpiresOn: '2028-05-31',
    });
    create.flush({ driver: driverDetail({ fullName: 'Rosa Quispe' }), pin: '482913' });
    await settle();
    expectList().flush(page([driverResponse({ fullName: 'Rosa Quispe' })]));
    await settle();

    expect(dialogElement()!.textContent).toContain('Chofer registrado');
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe('482913');
    expect(bodyText()).toContain('no se volverá a mostrar');

    findButton('Listo, ya lo anoté').click();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).not.toContain('482913');
    expect(bodyText()).toContain('Chofer Rosa Quispe registrado.');
  });

  it('el PIN no se cierra con Escape ni tocando fuera', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar chofer').click();
    await settle();
    const form = dialogElement()!;
    for (const [label, value] of [
      ['Nombre completo', 'Rosa Quispe'],
      ['CI', '7000003'],
      ['Teléfono', '70000003'],
      ['N.º de licencia', 'L-3'],
      ['Categoría', 'B'],
      ['Vencimiento de la licencia', '2028-05-31'],
    ]) {
      typeInto(inputByLabel(label, form), value);
    }
    await settle();
    findButton('Guardar chofer').click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/drivers` && req.method === 'POST')
      .flush({ driver: driverDetail(), pin: '111222' });
    await settle();
    expectList().flush(page([]));
    await settle();
    pressEscape();
    clickBackdrop();
    await settle();
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe('111222');
  });

  it('Escape o tocar fuera mientras se guarda no cierra el formulario ni pierde el PIN', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar chofer').click();
    await settle();
    const form = dialogElement()!;
    for (const [label, value] of [
      ['Nombre completo', 'Rosa Quispe'],
      ['CI', '7000003'],
      ['Teléfono', '70000003'],
      ['N.º de licencia', 'L-3'],
      ['Categoría', 'B'],
      ['Vencimiento de la licencia', '2028-05-31'],
    ]) {
      typeInto(inputByLabel(label, form), value);
    }
    await settle();
    findButton('Guardar chofer').click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/drivers` && req.method === 'POST',
    );
    pressEscape();
    clickBackdrop();
    await settle();
    expect(dialogElement()?.textContent).toContain('Registrar chofer');

    create.flush({ driver: driverDetail(), pin: '654321' });
    await settle();
    expectList().flush(page([]));
    await settle();
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe('654321');
  });

  it('el formulario se cierra con Escape o tocando fuera cuando no se está guardando', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar chofer').click();
    await settle();
    pressEscape();
    await settle();
    expect(dialogElement()).toBeNull();
    findButton('Registrar chofer').click();
    await settle();
    clickBackdrop();
    await settle();
    expect(dialogElement()).toBeNull();
  });

  it('muestra el CI duplicado en su campo', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar chofer').click();
    await settle();
    const form = dialogElement()!;
    for (const [label, value] of [
      ['Nombre completo', 'Rosa Quispe'],
      ['CI', '7000001'],
      ['Teléfono', '70000003'],
      ['N.º de licencia', 'L-3'],
      ['Categoría', 'B'],
      ['Vencimiento de la licencia', '2028-05-31'],
    ]) {
      typeInto(inputByLabel(label, form), value);
    }
    await settle();
    findButton('Guardar chofer').click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/drivers` && req.method === 'POST')
      .flush(
        { type: 'duplicate', detail: 'Ese CI ya está registrado en la central.', field: 'ci' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    const ci = inputByLabel('CI', dialogElement()!);
    expect(ci.getAttribute('aria-invalid')).toBe('true');
    expect(dialogElement()!.textContent).toContain('Ese CI ya está registrado en la central.');
    expect(document.querySelector('[data-testid="secret"]')).toBeNull();
  });

  it('el operador no puede registrar choferes', async () => {
    await render('TenantOperator');
    expectList().flush(page([]));
    await settle();
    expect(queryButton('Registrar chofer')).toBeNull();
    expect(bodyText()).toContain('Aún no hay choferes registrados');
    expect(bodyText()).toContain('El administrador de la central registra a los choferes.');
  });
});
