import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { OwnerDetailResponse } from '../../../api/models/owner-detail-response';
import { OwnerResponse } from '../../../api/models/owner-response';
import { UserRole } from '../../../api/models/user-role';
import { SEARCH_DEBOUNCE_MS } from '../../../shared/ui/debounced';
import {
  bodyText,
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
import { openOwnerForm } from './owner-form-dialog';
import { OwnerList } from './owner-list';

function ownerResponse(overrides: Partial<OwnerResponse> = {}): OwnerResponse {
  return {
    id: 'prop-1',
    fullName: 'Luis Flores',
    ci: '4455667',
    phone: '70011223',
    busCount: 2,
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 1,
    ...overrides,
  };
}

function ownerDetail(overrides: Partial<OwnerDetailResponse> = {}): OwnerDetailResponse {
  const { busCount: _busCount, ...owner } = ownerResponse();
  return { ...owner, buses: [], ...overrides };
}

describe('OwnerList', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OwnerList>;

  async function render(role: UserRole = 'TenantAdmin') {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OwnerList);
    await settle();
  }

  function expectList() {
    return http.expectOne((req) => req.url === `${TEST_API}/admin/owners` && req.method === 'GET');
  }

  afterEach(() => http.verify());

  it('lista los propietarios con sus buses y marca los datos que faltan', async () => {
    await render();
    const request = expectList();
    expect(request.request.params.get('page')).toBe('1');
    expect(request.request.params.has('q')).toBe(false);
    request.flush(
      page([
        ownerResponse(),
        ownerResponse({ id: 'prop-2', fullName: 'Ana Rojas', ci: null, phone: null, busCount: 0 }),
      ]),
    );
    await settle();
    expect(bodyText()).toContain('2 propietarios');
    const rows = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rows[0].textContent).toContain('Luis Flores');
    expect(rows[0].textContent).toContain('4455667');
    expect(rows[1].textContent).toContain('—');
  });

  it('busca por nombre o CI y ofrece quitar la búsqueda', async () => {
    await render();
    expectList().flush(page([ownerResponse()]));
    await settle();
    const search = fixture.nativeElement.querySelector('input[type="search"]') as HTMLInputElement;
    typeInto(search, 'zzz');
    await new Promise((resolve) => setTimeout(resolve, SEARCH_DEBOUNCE_MS + 50));
    await settle();
    const request = expectList();
    expect(request.request.params.get('q')).toBe('zzz');
    request.flush(page([]));
    await settle();
    expect(bodyText()).toContain('Ningún propietario coincide con la búsqueda');
    findButton('Quitar búsqueda').click();
    await new Promise((resolve) => setTimeout(resolve, SEARCH_DEBOUNCE_MS + 50));
    await settle();
    expect(expectList().request.params.has('q')).toBe(false);
  });

  it('guía con un estado vacío y registra sin CI ni teléfono', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    expect(bodyText()).toContain('Aún no hay propietarios registrados');
    findButton('Registrar el primer propietario').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), '  Ana Rojas ');
    await settle();
    findButton('Guardar propietario', form).click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/owners` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({ fullName: 'Ana Rojas', ci: null, phone: null });
    create.flush(ownerDetail({ id: 'prop-2', fullName: 'Ana Rojas', ci: null, phone: null }));
    await settle();
    expectList().flush(page([ownerResponse({ id: 'prop-2', fullName: 'Ana Rojas' })]));
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).toContain('Propietario Ana Rojas registrado.');
  });

  it('pide el nombre antes de enviar', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar propietario').click();
    await settle();
    findButton('Guardar propietario', dialogElement()!).click();
    await settle();
    expect(inputByLabel('Nombre completo', dialogElement()!).getAttribute('aria-invalid')).toBe(
      'true',
    );
    http.expectNone((req) => req.method === 'POST');
  });

  it('muestra el CI duplicado en su campo', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    findButton('Registrar propietario').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), 'Ana Rojas');
    typeInto(inputByLabel('CI (opcional)', form), '4455667');
    await settle();
    findButton('Guardar propietario', form).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/owners` && req.method === 'POST')
      .flush(
        { type: 'duplicate', detail: 'Ese CI ya está registrado en la central.', field: 'ci' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    const ci = inputByLabel('CI (opcional)', dialogElement()!);
    expect(ci.getAttribute('aria-invalid')).toBe('true');
    expect(dialogElement()!.textContent).toContain('Ese CI ya está registrado en la central.');
  });

  it('el operador solo consulta', async () => {
    await render('TenantOperator');
    expectList().flush(page([]));
    await settle();
    expect(queryButton('Registrar propietario')).toBeNull();
    expect(bodyText()).toContain('El administrador de la central registra a los propietarios.');
  });
});

describe('OwnerFormDialog', () => {
  it('edita un propietario con PUT y devuelve el guardado', async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    const http = TestBed.inject(HttpTestingController);
    const result = openOwnerForm(TestBed.inject(Dialog), ownerDetail());
    await settle();
    const form = dialogElement()!;
    expect(form.textContent).toContain('Editar propietario');
    expect(inputByLabel('CI (opcional)', form).value).toBe('4455667');
    typeInto(inputByLabel('Teléfono (opcional)', form), '');
    await settle();
    findButton('Guardar propietario', form).click();
    await settle();
    const update = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/owners/prop-1` && req.method === 'PUT',
    );
    expect(update.request.body).toEqual({
      fullName: 'Luis Flores',
      ci: '4455667',
      phone: null,
      version: 1,
    });
    const saved = ownerDetail({ phone: null });
    update.flush(saved);
    expect(await result).toEqual(saved);
    http.verify();
  });

  it('con versión vieja no se cierra y al recargar conserva lo escrito', async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    const http = TestBed.inject(HttpTestingController);
    const result = openOwnerForm(TestBed.inject(Dialog), ownerDetail());
    await settle();
    typeInto(inputByLabel('Teléfono (opcional)', dialogElement()!), '79999999');
    await settle();
    findButton('Guardar propietario', dialogElement()!).click();
    await settle();
    const isUpdate = (req: { url: string; method: string }) =>
      req.url === `${TEST_API}/admin/owners/prop-1` && req.method === 'PUT';
    http.expectOne(isUpdate).flush(
      {
        type: 'concurrency-conflict',
        detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.textContent).toContain('Otro usuario modificó este registro.');
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/owners/prop-1` && req.method === 'GET')
      .flush(ownerDetail({ fullName: 'Luis Flores Rojas', version: 9 }));
    await settle();
    const form = dialogElement()!;
    expect(inputByLabel('Nombre completo', form).value).toBe('Luis Flores Rojas');
    expect(inputByLabel('Teléfono (opcional)', form).value).toBe('79999999');
    findButton('Guardar propietario', form).click();
    await settle();
    const retry = http.expectOne(isUpdate);
    expect(retry.request.body).toEqual({
      fullName: 'Luis Flores Rojas',
      ci: '4455667',
      phone: '79999999',
      version: 9,
    });
    retry.flush(ownerDetail({ fullName: 'Luis Flores Rojas', phone: '79999999', version: 10 }));
    expect((await result)?.version).toBe(10);
    http.verify();
  });
});
