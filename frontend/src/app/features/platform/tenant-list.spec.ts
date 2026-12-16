import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { TenantResponse } from '../../api/models/tenant-response';
import { UserResponse } from '../../api/models/user-response';
import {
  bodyText,
  dialogElement,
  findButton,
  inputByLabel,
  page,
  pressEscape,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { TenantList } from './tenant-list';

function tenantResponse(overrides: Partial<TenantResponse> = {}): TenantResponse {
  return {
    id: 't1',
    name: 'Central de prueba',
    slug: 'central-prueba',
    status: 'Active',
    createdAt: '2026-11-20T14:00:00Z',
    updatedAt: '2026-11-20T14:00:00Z',
    version: 2,
    ...overrides,
  };
}

function adminResponse(): UserResponse {
  return {
    id: 'u9',
    email: 'pio@xii.bo',
    fullName: 'Marco Antezana',
    role: 'TenantAdmin',
    status: 'Active',
    mfaEnabled: false,
    mustChangePassword: true,
    lastLoginAt: null,
    createdAt: '2026-12-16T14:00:00Z',
    updatedAt: '2026-12-16T14:00:00Z',
    version: 1,
  };
}

describe('TenantList', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<TenantList>;

  async function render() {
    TestBed.configureTestingModule({ providers: providePanelTesting('PlatformAdmin', null) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(TenantList);
    await settle();
    expectList().flush(
      page([
        tenantResponse(),
        tenantResponse({ id: 't2', name: 'Norte', slug: 'norte', status: 'Suspended' }),
      ]),
    );
    await settle();
  }

  function expectList(): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/platform/tenants` && req.method === 'GET',
    );
  }

  function expectCreate(): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/platform/tenants` && req.method === 'POST',
    );
  }

  async function openCreate(): Promise<HTMLElement> {
    findButton('Nueva central').click();
    await settle();
    return dialogElement()!;
  }

  async function fill(form: HTMLElement) {
    typeInto(inputByLabel('Nombre de la central', form), 'Sindicato Pío XII');
    typeInto(inputByLabel('Nombre completo', form), 'Marco Antezana');
    typeInto(inputByLabel('Correo', form), 'pio@xii.bo');
    await settle();
  }

  afterEach(() => http.verify());

  it('lista las centrales con su identificador, estado y alta', async () => {
    await render();
    const rows = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rows[0].textContent).toContain('central-prueba');
    expect(rows[0].textContent).toContain('Activa');
    expect(rows[0].textContent).toContain('20/11/2026');
    expect(rows[1].textContent).toContain('Suspendida');
  });

  it('sugiere el identificador desde el nombre hasta que el usuario lo edita', async () => {
    await render();
    const form = await openCreate();
    expect(form.textContent).toContain('No se puede cambiar después.');
    typeInto(inputByLabel('Nombre de la central', form), 'Cooperativa Señor de Exaltación');
    await settle();
    const slug = inputByLabel('Identificador', form);
    expect(slug.value).toBe('cooperativa-senor-de-exaltacion');

    typeInto(slug, 'exaltacion');
    await settle();
    typeInto(inputByLabel('Nombre de la central', form), 'Cooperativa Exaltación Norte');
    await settle();
    expect(inputByLabel('Identificador', form).value).toBe('exaltacion');
  });

  it('muestra el identificador y el correo duplicados en sus campos', async () => {
    await render();
    const form = await openCreate();
    await fill(form);
    findButton('Crear central', form).click();
    await settle();
    expectCreate().flush(
      { type: 'duplicate', detail: 'Ya existe una central con ese identificador.', field: 'slug' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(inputByLabel('Identificador', form).getAttribute('aria-invalid')).toBe('true');
    expect(form.textContent).toContain('Ya existe una central con ese identificador.');

    typeInto(inputByLabel('Identificador', form), 'pio-xii-2');
    await settle();
    findButton('Crear central', form).click();
    await settle();
    expectCreate().flush(
      { type: 'duplicate', detail: 'Ese correo ya está registrado.', field: 'email' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(inputByLabel('Correo', form).getAttribute('aria-invalid')).toBe('true');
    expect(form.textContent).toContain('Ese correo ya está registrado.');
  });

  it('crea la central, muestra la contraseña temporal una vez y abre su ficha', async () => {
    await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const form = await openCreate();
    await fill(form);
    findButton('Crear central', form).click();
    await settle();
    const create = expectCreate();
    expect(create.request.body).toEqual({
      name: 'Sindicato Pío XII',
      slug: 'sindicato-pio-xii',
      admin: { fullName: 'Marco Antezana', email: 'pio@xii.bo' },
    });
    create.flush({
      tenant: tenantResponse({ id: 't9', name: 'Sindicato Pío XII', slug: 'sindicato-pio-xii' }),
      admin: adminResponse(),
      adminTemporaryPassword: 'Tmp-Pio-7310',
    });
    await settle(8);
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe(
      'Tmp-Pio-7310',
    );
    expect(dialogElement()!.textContent).toContain('Marco Antezana');
    pressEscape();
    await settle();
    expect(dialogElement()).not.toBeNull();
    expect(navigate).not.toHaveBeenCalled();
    findButton('Listo, ya la anoté').click();
    await settle(8);
    expect(bodyText()).not.toContain('Tmp-Pio-7310');
    expect(navigate).toHaveBeenCalledWith(['/plataforma', 't9'], {
      state: { notice: 'Central Sindicato Pío XII creada.' },
    });
  });
});
