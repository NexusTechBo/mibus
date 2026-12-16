import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TenantDetailResponse } from '../../api/models/tenant-detail-response';
import {
  bodyText,
  dialogElement,
  findButton,
  inputByLabel,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { SUSPEND_MESSAGE, TenantDetail } from './tenant-detail';

function tenantDetail(overrides: Partial<TenantDetailResponse> = {}): TenantDetailResponse {
  return {
    id: 't1',
    name: 'Central de prueba',
    slug: 'central-prueba',
    status: 'Active',
    createdAt: '2026-11-20T14:00:00Z',
    updatedAt: '2026-11-20T14:00:00Z',
    version: 5,
    admins: [
      {
        id: 'u1',
        email: 'admin@central.bo',
        fullName: 'Ana Rojas',
        status: 'Active',
        mfaEnabled: true,
      },
      {
        id: 'u4',
        email: 'luis@central.bo',
        fullName: 'Luis Flores',
        status: 'Disabled',
        mfaEnabled: false,
      },
    ],
    ...overrides,
  };
}

const CONCURRENCY = {
  type: 'concurrency-conflict',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};

describe('TenantDetail', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<TenantDetail>;

  async function render(detail = tenantDetail()) {
    TestBed.configureTestingModule({ providers: providePanelTesting('PlatformAdmin', null) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(TenantDetail);
    fixture.componentRef.setInput('id', 't1');
    await settle();
    expectGet().flush(detail);
    await settle();
  }

  function expectGet(): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/platform/tenants/t1` && req.method === 'GET',
    );
  }

  function expectUpdate(): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/platform/tenants/t1` && req.method === 'PUT',
    );
  }

  function adminRow(email: string): HTMLElement {
    return fixture.nativeElement.querySelector(`tr[data-admin="${email}"]`);
  }

  afterEach(() => http.verify());

  it('muestra los datos y los administradores con su estado y 2FA', async () => {
    await render();
    expect(bodyText()).toContain('central-prueba');
    expect(adminRow('admin@central.bo').textContent).toContain('Configurada');
    expect(adminRow('luis@central.bo').textContent).toContain('Deshabilitado');
    expect(adminRow('luis@central.bo').textContent).toContain('Pendiente');
  });

  it('a un administrador deshabilitado no le ofrece restablecer el acceso y explica qué hacer', async () => {
    await render();
    const disabled = adminRow('luis@central.bo');
    expect(disabled.querySelector('button')).toBeNull();
    expect(disabled.querySelector('[data-testid="disabled-admin-hint"]')?.textContent).toContain(
      'agregue uno nuevo',
    );
    expect(adminRow('admin@central.bo').querySelector('button')?.textContent?.trim()).toBe(
      'Restablecer acceso',
    );
  });

  it('suspende con la versión de la ficha y explica el efecto', async () => {
    await render();
    findButton('Suspender').click();
    await settle();
    const confirm = dialogElement()!;
    expect(confirm.textContent).toContain(SUSPEND_MESSAGE);
    expect(SUSPEND_MESSAGE).toContain('perderán el acceso');
    expect(SUSPEND_MESSAGE).toContain('se cierran solos tras 60 minutos sin señal');
    findButton('Suspender', confirm).click();
    await settle();
    const update = expectUpdate();
    expect(update.request.body).toEqual({
      name: 'Central de prueba',
      status: 'Suspended',
      version: 5,
    });
    update.flush({ ...tenantDetail({ status: 'Suspended', version: 6 }), admins: undefined });
    await settle(8);
    expectGet().flush(tenantDetail({ status: 'Suspended', version: 6 }));
    await settle();
    expect(bodyText()).toContain('Central suspendida.');
    expect(bodyText()).toContain('La central está suspendida');
    expect(findButton('Reactivar')).toBeTruthy();
  });

  it('con una versión vieja al suspender recarga la ficha', async () => {
    await render();
    findButton('Suspender').click();
    await settle();
    findButton('Suspender', dialogElement()!).click();
    await settle();
    expectUpdate().flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    expect(dialogElement()!.textContent).toContain('Otro usuario modificó este registro.');
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    expect(dialogElement()).toBeNull();
    expectGet().flush(tenantDetail({ name: 'Central renombrada', version: 8 }));
    await settle();
    expect(bodyText()).toContain('Se cargaron los datos actuales.');
    expect(bodyText()).toContain('Central renombrada');
  });

  it('renombra con la versión y combina si otro la modificó', async () => {
    await render();
    findButton('Renombrar').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre de la central', form), 'Central Cochabamba');
    await settle();
    findButton('Guardar nombre', form).click();
    await settle();
    const first = expectUpdate();
    expect(first.request.body).toEqual({
      name: 'Central Cochabamba',
      status: 'Active',
      version: 5,
    });
    first.flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    findButton('Volver a cargar', form).click();
    await settle();
    expectGet().flush(tenantDetail({ status: 'Suspended', version: 9 }));
    await settle();
    expect(inputByLabel('Nombre de la central', form).value).toBe('Central Cochabamba');
    findButton('Guardar nombre', form).click();
    await settle();
    const retry = expectUpdate();
    expect(retry.request.body).toEqual({
      name: 'Central Cochabamba',
      status: 'Suspended',
      version: 9,
    });
    retry.flush({
      ...tenantDetail({ name: 'Central Cochabamba', version: 10 }),
      admins: undefined,
    });
    await settle(8);
    expectGet().flush(tenantDetail({ name: 'Central Cochabamba', version: 10 }));
    await settle();
    expect(bodyText()).toContain('La central ahora se llama Central Cochabamba.');
  });

  it('agrega un administrador y muestra su contraseña temporal una vez', async () => {
    await render();
    findButton('Agregar administrador').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), 'Rosa Quispe');
    typeInto(inputByLabel('Correo', form), 'rosa@central.bo');
    await settle();
    findButton('Agregar administrador', form).click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/platform/tenants/t1/admins` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({ fullName: 'Rosa Quispe', email: 'rosa@central.bo' });
    create.flush({
      user: {
        id: 'u7',
        email: 'rosa@central.bo',
        fullName: 'Rosa Quispe',
        role: 'TenantAdmin',
        status: 'Active',
        mfaEnabled: false,
        mustChangePassword: true,
        lastLoginAt: null,
        createdAt: '2026-12-16T14:00:00Z',
        updatedAt: '2026-12-16T14:00:00Z',
        version: 1,
      },
      temporaryPassword: 'Tmp-Rosa-1234',
    });
    await settle(8);
    expectGet().flush(tenantDetail());
    await settle();
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe(
      'Tmp-Rosa-1234',
    );
    findButton('Listo, ya la anoté').click();
    await settle(8);
    expect(bodyText()).not.toContain('Tmp-Rosa-1234');
    expect(bodyText()).toContain('Rosa Quispe ya es administrador de Central de prueba.');
  });

  it('muestra el correo duplicado del administrador en su campo', async () => {
    await render();
    findButton('Agregar administrador').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), 'Rosa Quispe');
    typeInto(inputByLabel('Correo', form), 'admin@central.bo');
    await settle();
    findButton('Agregar administrador', form).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/platform/tenants/t1/admins`)
      .flush(
        { type: 'duplicate', detail: 'Ese correo ya está registrado.', field: 'email' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    expect(inputByLabel('Correo', form).getAttribute('aria-invalid')).toBe('true');
  });

  it('restablece el acceso de un administrador (C7) y muestra la contraseña una vez', async () => {
    await render();
    findButton('Restablecer acceso', adminRow('admin@central.bo')).click();
    await settle();
    expect(dialogElement()!.textContent).toContain('¿Restablecer el acceso de Ana Rojas?');
    findButton('Restablecer acceso', dialogElement()!).click();
    await settle();
    http
      .expectOne(
        (req) =>
          req.url === `${TEST_API}/platform/tenants/t1/admins/u1/reset-access` &&
          req.method === 'POST',
      )
      .flush({ temporaryPassword: 'Tmp-Luis-5555' });
    await settle(8);
    expectGet().flush(tenantDetail());
    await settle();
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe(
      'Tmp-Luis-5555',
    );
    expect(dialogElement()!.textContent).toContain('admin@central.bo');
    findButton('Listo, ya la anoté').click();
    await settle(8);
    expect(bodyText()).not.toContain('Tmp-Luis-5555');
    expect(bodyText()).toContain('Acceso de Ana Rojas restablecido.');
  });
});
