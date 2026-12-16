import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { LineResponse } from '../../../api/models/line-response';
import { LineSelectionStore } from '../../../core/lines/line-selection.store';
import {
  afterSearchDebounce,
  bodyText,
  dialogElement,
  findButton,
  inputByLabel,
  page,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../../testing/panel-testing';
import { LineList } from './line-list';

function lineResponse(overrides: Partial<LineResponse> = {}): LineResponse {
  return {
    id: 'linea-105',
    code: '105',
    name: 'Sindicato Central',
    color: '#0E6B55',
    active: true,
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 4,
    ...overrides,
  };
}

const CONCURRENCY = {
  type: 'concurrency-conflict',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};

describe('LineList', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<LineList>;
  let selectionReload: ReturnType<typeof vi.spyOn>;

  async function render() {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    selectionReload = vi.spyOn(TestBed.inject(LineSelectionStore), 'reload');
    fixture = TestBed.createComponent(LineList);
    await settle();
  }

  function expectList(): TestRequest {
    return http.expectOne((req) => req.url === `${TEST_API}/admin/lines` && req.method === 'GET');
  }

  function isUpdate(req: { url: string; method: string }) {
    return req.url === `${TEST_API}/admin/lines/linea-105` && req.method === 'PUT';
  }

  function row(code: string): HTMLElement {
    return fixture.nativeElement.querySelector(`tr[data-line="${code}"]`);
  }

  afterEach(() => http.verify());

  it('lista todas las líneas y filtra por activas o inactivas volviendo a la página 1', async () => {
    await render();
    const first = expectList();
    expect(first.request.params.has('active')).toBe(false);
    first.flush(
      page(
        [lineResponse(), lineResponse({ id: 'linea-210', code: '210', active: false })],
        45,
        1,
        20,
      ),
    );
    await settle();
    expect(row('105').textContent).toContain('Activa');
    expect(row('210').textContent).toContain('Inactiva');

    findButton('Siguiente').click();
    await settle();
    const second = expectList();
    expect(second.request.params.get('page')).toBe('2');
    second.flush(page([lineResponse()], 45, 2, 20));
    await settle();

    const status = fixture.nativeElement.querySelector('select') as HTMLSelectElement;
    typeInto(status, 'inactive');
    await settle();
    const inactive = expectList();
    expect(inactive.request.params.get('active')).toBe('false');
    expect(inactive.request.params.get('page')).toBe('1');
    inactive.flush(page([]));
    await settle();
    expect(bodyText()).toContain('Ninguna línea coincide con los filtros');

    typeInto(status, 'active');
    await settle();
    expect(expectList().request.params.get('active')).toBe('true');
  });

  it('busca por código o nombre', async () => {
    await render();
    expectList().flush(page([lineResponse()]));
    await settle();
    typeInto(fixture.nativeElement.querySelector('input[type="search"]'), '105');
    await afterSearchDebounce();
    expect(expectList().request.params.get('q')).toBe('105');
  });

  it('registra una línea con el color normalizado y recarga el selector de líneas', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    expect(bodyText()).toContain('La central aún no tiene líneas');
    findButton('Registrar la primera línea').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Código', form), ' 210 ');
    typeInto(inputByLabel('Nombre', form), 'Cooperativa Norte');
    typeInto(inputByLabel('Color (hexadecimal)', form), 'c62828');
    await settle();
    expect((form.querySelector('input[type="color"]') as HTMLInputElement).value).toBe('#c62828');
    findButton('Guardar línea', form).click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/lines` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({
      code: '210',
      name: 'Cooperativa Norte',
      color: '#C62828',
    });
    create.flush(lineResponse({ id: 'linea-210', code: '210', color: '#C62828' }));
    await settle();
    expectList().flush(page([lineResponse({ id: 'linea-210', code: '210' })]));
    await settle();
    expect(selectionReload).toHaveBeenCalledTimes(1);
    expect(bodyText()).toContain('Línea 210 registrada.');
  });

  it('el selector de color nativo actualiza el campo hexadecimal', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar línea').click();
    await settle();
    const form = dialogElement()!;
    typeInto(form.querySelector('input[type="color"]') as HTMLInputElement, '#1565c0');
    await settle();
    expect(inputByLabel('Color (hexadecimal)', form).value).toBe('#1565C0');
  });

  it('muestra el código duplicado en su campo', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar línea').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Código', form), '105');
    typeInto(inputByLabel('Nombre', form), 'Otra');
    await settle();
    findButton('Guardar línea', form).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/lines` && req.method === 'POST')
      .flush(
        { type: 'duplicate', detail: 'Ya existe una línea con ese código.', field: 'code' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    expect(inputByLabel('Código', dialogElement()!).getAttribute('aria-invalid')).toBe('true');
    expect(dialogElement()!.textContent).toContain('Ya existe una línea con ese código.');
    expect(selectionReload).not.toHaveBeenCalled();
  });

  it('al editar con una versión vieja conserva lo escrito, combina y reintenta', async () => {
    await render();
    expectList().flush(page([lineResponse()]));
    await settle();
    findButton('Editar', row('105')).click();
    await settle();
    typeInto(inputByLabel('Nombre', dialogElement()!), 'Sindicato Central 105');
    await settle();
    findButton('Guardar línea', dialogElement()!).click();
    await settle();
    const update = http.expectOne(isUpdate);
    expect(update.request.body).toEqual({
      code: '105',
      name: 'Sindicato Central 105',
      color: '#0E6B55',
      active: true,
      version: 4,
    });
    update.flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    expect(dialogElement()!.textContent).toContain('Otro usuario modificó este registro.');
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/lines/linea-105` && req.method === 'GET')
      .flush(lineResponse({ color: '#C62828', version: 7 }));
    await settle();
    const form = dialogElement()!;
    expect(inputByLabel('Nombre', form).value).toBe('Sindicato Central 105');
    expect(inputByLabel('Color (hexadecimal)', form).value).toBe('#C62828');
    findButton('Guardar línea', form).click();
    await settle();
    const retry = http.expectOne(isUpdate);
    expect(retry.request.body).toMatchObject({
      name: 'Sindicato Central 105',
      color: '#C62828',
      version: 7,
    });
    retry.flush(lineResponse({ name: 'Sindicato Central 105', version: 8 }));
    await settle();
    expectList().flush(page([lineResponse({ name: 'Sindicato Central 105', version: 8 })]));
    await settle();
    expect(selectionReload).toHaveBeenCalledTimes(1);
    expect(bodyText()).toContain('Cambios de la línea 105 guardados.');
  });

  it('no desactiva una línea con turnos activos y lo explica en la confirmación', async () => {
    await render();
    expectList().flush(page([lineResponse()]));
    await settle();
    findButton('Desactivar', row('105')).click();
    await settle();
    expect(dialogElement()!.textContent).toContain('¿Desactivar la línea 105?');
    findButton('Desactivar', dialogElement()!).click();
    await settle();
    const update = http.expectOne(isUpdate);
    expect(update.request.body).toEqual({
      code: '105',
      name: 'Sindicato Central',
      color: '#0E6B55',
      active: false,
      version: 4,
    });
    update.flush(
      {
        type: 'line-has-active-shifts',
        detail: 'La línea tiene 2 turno(s) activo(s). Ciérrelos antes de desactivarla.',
        activeShifts: 2,
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.textContent).toContain(
      'La línea tiene 2 turno(s) activo(s). Ciérrelos antes de desactivarla.',
    );
    expect(dialogElement()!.textContent).not.toContain('Volver a cargar');
    expect(selectionReload).not.toHaveBeenCalled();
    findButton('Cancelar', dialogElement()!).click();
    await settle();
    expect(dialogElement()).toBeNull();
  });

  it('activa una línea inactiva y recarga la lista y el selector', async () => {
    await render();
    expectList().flush(page([lineResponse({ active: false })]));
    await settle();
    findButton('Activar', row('105')).click();
    await settle();
    findButton('Activar', dialogElement()!).click();
    await settle();
    const update = http.expectOne(isUpdate);
    expect(update.request.body).toMatchObject({ active: true, version: 4 });
    update.flush(lineResponse({ version: 5 }));
    await settle();
    expectList().flush(page([lineResponse({ version: 5 })]));
    await settle();
    expect(selectionReload).toHaveBeenCalledTimes(1);
    expect(bodyText()).toContain('Línea 105 activada.');
  });

  it('con una versión vieja al cambiar el estado recarga la lista', async () => {
    await render();
    expectList().flush(page([lineResponse()]));
    await settle();
    findButton('Desactivar', row('105')).click();
    await settle();
    findButton('Desactivar', dialogElement()!).click();
    await settle();
    http.expectOne(isUpdate).flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    expect(dialogElement()).toBeNull();
    expectList().flush(page([lineResponse({ version: 9 })]));
    await settle();
    expect(bodyText()).toContain('Se cargaron los datos actuales.');
    expect(selectionReload).not.toHaveBeenCalled();
  });
});
