import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { UserResponse } from '../../../api/models/user-response';
import { SessionStore } from '../../../core/auth/session.store';
import {
  bodyText,
  clickBackdrop,
  dialogElement,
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
import { UserList } from './user-list';

function userResponse(overrides: Partial<UserResponse> = {}): UserResponse {
  return {
    id: 'u2',
    email: 'rosa@central.bo',
    fullName: 'Rosa Quispe',
    role: 'TenantOperator',
    status: 'Active',
    mfaEnabled: true,
    mustChangePassword: false,
    lastLoginAt: '2026-12-15T13:05:00Z',
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 3,
    ...overrides,
  };
}

const SELF = userResponse({
  id: 'u1',
  email: 'admin@central.bo',
  fullName: 'Ana Rojas',
  role: 'TenantAdmin',
  version: 11,
});

const CONCURRENCY = {
  type: 'concurrency-conflict',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};

describe('UserList', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<UserList>;

  async function render(users: UserResponse[] = [SELF, userResponse()]) {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(UserList);
    await settle();
    expectList().flush(page(users));
    await settle();
  }

  function expectList(): TestRequest {
    return http.expectOne((req) => req.url === `${TEST_API}/admin/users` && req.method === 'GET');
  }

  function row(email: string): HTMLElement {
    return fixture.nativeElement.querySelector(`tr[data-user="${email}"]`);
  }

  function secret(): string | undefined {
    return document.querySelector('[data-testid="secret"]')?.textContent?.trim();
  }

  afterEach(() => http.verify());

  it('muestra rol, estado, 2FA, contraseña pendiente y último ingreso', async () => {
    await render([
      SELF,
      userResponse({
        id: 'u3',
        email: 'nuevo@central.bo',
        fullName: 'Juan Vargas',
        mfaEnabled: false,
        mustChangePassword: true,
        lastLoginAt: null,
        status: 'Disabled',
      }),
    ]);
    expect(row('admin@central.bo').textContent).toContain('(usted)');
    expect(row('admin@central.bo').textContent).toContain('Administrador de la central');
    const pending = row('nuevo@central.bo').textContent!;
    expect(pending).toContain('Operador');
    expect(pending).toContain('Deshabilitado');
    expect(pending).toContain('Pendiente');
    expect(pending).toContain('Debe cambiarla');
    expect(pending).toContain('Nunca');
    expect(row('admin@central.bo').textContent).toContain('Configurada');
  });

  it('al usuario propio solo le ofrece editar el nombre y el enlace a Mi cuenta', async () => {
    await render();
    const own = row('admin@central.bo');
    expect(queryButton('Deshabilitar', own)).toBeNull();
    expect(queryButton('Restablecer acceso', own)).toBeNull();
    expect(own.querySelector('a[href="/cuenta"]')?.textContent?.trim()).toBe('Mi cuenta');
    expect(queryButton('Deshabilitar', row('rosa@central.bo'))).not.toBeNull();

    const reloadProfile = vi.spyOn(TestBed.inject(SessionStore), 'reloadProfile');
    findButton('Editar', own).click();
    await settle();
    const form = dialogElement()!;
    expect(form.querySelector('select')).toBeNull();
    expect(form.textContent).toContain('No puede cambiar su propio rol');
    typeInto(inputByLabel('Nombre completo', form), 'Ana Rojas Vargas');
    await settle();
    findButton('Guardar cambios', form).click();
    await settle();
    const update = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/users/u1` && req.method === 'PUT',
    );
    expect(update.request.body).toEqual({
      fullName: 'Ana Rojas Vargas',
      role: 'TenantAdmin',
      status: 'Active',
      version: 11,
    });
    update.flush({ ...SELF, fullName: 'Ana Rojas Vargas', version: 12 });
    await settle();
    expectList().flush(page([{ ...SELF, fullName: 'Ana Rojas Vargas' }]));
    await settle();
    expect(reloadProfile).toHaveBeenCalledTimes(1);
  });

  it('agrega un usuario y muestra la contraseña temporal una sola vez, sin cerrarse con Escape', async () => {
    await render();
    findButton('Agregar usuario').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), ' Juan Vargas ');
    typeInto(inputByLabel('Correo', form), 'juan@central.bo');
    typeInto(form.querySelector('select')!, 'TenantAdmin');
    await settle();
    findButton('Agregar usuario', form).click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/users` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({
      fullName: 'Juan Vargas',
      email: 'juan@central.bo',
      role: 'TenantAdmin',
    });
    create.flush({
      user: userResponse({ id: 'u3', fullName: 'Juan Vargas', email: 'juan@central.bo' }),
      temporaryPassword: 'Tmp-Juan-4821',
    });
    await settle();
    expectList().flush(page([SELF]));
    await settle();
    expect(secret()).toBe('Tmp-Juan-4821');
    pressEscape();
    clickBackdrop();
    await settle();
    expect(secret()).toBe('Tmp-Juan-4821');
    findButton('Listo, ya la anoté').click();
    await settle();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).not.toContain('Tmp-Juan-4821');
    expect(bodyText()).toContain('Usuario Juan Vargas agregado.');
  });

  it('muestra el correo duplicado en su campo', async () => {
    await render();
    findButton('Agregar usuario').click();
    await settle();
    const form = dialogElement()!;
    typeInto(inputByLabel('Nombre completo', form), 'Rosa');
    typeInto(inputByLabel('Correo', form), 'rosa@central.bo');
    await settle();
    findButton('Agregar usuario', form).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/users` && req.method === 'POST')
      .flush(
        { type: 'duplicate', detail: 'Ese correo ya está registrado.', field: 'email' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    expect(inputByLabel('Correo', dialogElement()!).getAttribute('aria-invalid')).toBe('true');
    expect(dialogElement()!.textContent).toContain('Ese correo ya está registrado.');
  });

  it('muestra en el diálogo el error del último administrador al cambiar el rol', async () => {
    await render([SELF, userResponse({ role: 'TenantAdmin' })]);
    findButton('Editar', row('rosa@central.bo')).click();
    await settle();
    const form = dialogElement()!;
    typeInto(form.querySelector('select')!, 'TenantOperator');
    await settle();
    findButton('Guardar cambios', form).click();
    await settle();
    const update = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/users/u2` && req.method === 'PUT',
    );
    expect(update.request.body).toEqual({
      fullName: 'Rosa Quispe',
      role: 'TenantOperator',
      status: 'Active',
      version: 3,
    });
    update.flush(
      { type: 'conflict', detail: 'La central debe tener al menos un administrador activo.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()).not.toBeNull();
    expect(dialogElement()!.textContent).toContain(
      'La central debe tener al menos un administrador activo.',
    );
    expect(queryButton('Volver a cargar', dialogElement()!)).toBeNull();
  });

  it('muestra el error del último administrador en la confirmación al deshabilitar', async () => {
    await render([SELF, userResponse({ role: 'TenantAdmin' })]);
    findButton('Deshabilitar', row('rosa@central.bo')).click();
    await settle();
    findButton('Deshabilitar', dialogElement()!).click();
    await settle();
    const update = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/users/u2` && req.method === 'PUT',
    );
    expect(update.request.body).toMatchObject({ status: 'Disabled', version: 3 });
    update.flush(
      { type: 'conflict', detail: 'La central debe tener al menos un administrador activo.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.textContent).toContain(
      'La central debe tener al menos un administrador activo.',
    );
  });

  it('al editar con una versión vieja conserva lo escrito y reintenta con la versión nueva', async () => {
    await render();
    findButton('Editar', row('rosa@central.bo')).click();
    await settle();
    typeInto(inputByLabel('Nombre completo', dialogElement()!), 'Rosa Quispe Mamani');
    await settle();
    findButton('Guardar cambios', dialogElement()!).click();
    await settle();
    const isUpdate = (req: { url: string; method: string }) =>
      req.url === `${TEST_API}/admin/users/u2` && req.method === 'PUT';
    http.expectOne(isUpdate).flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/users/u2` && req.method === 'GET')
      .flush(userResponse({ role: 'TenantAdmin', version: 6 }));
    await settle();
    const form = dialogElement()!;
    expect(inputByLabel('Nombre completo', form).value).toBe('Rosa Quispe Mamani');
    expect(form.querySelector('select')!.value).toBe('TenantAdmin');
    findButton('Guardar cambios', form).click();
    await settle();
    const retry = http.expectOne(isUpdate);
    expect(retry.request.body).toEqual({
      fullName: 'Rosa Quispe Mamani',
      role: 'TenantAdmin',
      status: 'Active',
      version: 6,
    });
    retry.flush(userResponse({ fullName: 'Rosa Quispe Mamani', version: 7 }));
    await settle();
    expectList().flush(page([SELF]));
  });

  it('con una versión vieja al deshabilitar recarga la lista', async () => {
    await render();
    findButton('Deshabilitar', row('rosa@central.bo')).click();
    await settle();
    findButton('Deshabilitar', dialogElement()!).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/users/u2` && req.method === 'PUT')
      .flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    expectList().flush(page([SELF, userResponse({ version: 5 })]));
    await settle();
    expect(bodyText()).toContain('Se cargaron los datos actuales.');
  });

  it('a un usuario deshabilitado no le ofrece restablecer el acceso hasta habilitarlo', async () => {
    await render([SELF, userResponse({ status: 'Disabled' })]);
    const disabled = row('rosa@central.bo');
    expect(queryButton('Restablecer acceso', disabled)).toBeNull();
    expect(queryButton('Habilitar', disabled)).not.toBeNull();
  });

  it('restablece el acceso y muestra la contraseña temporal una vez', async () => {
    await render();
    findButton('Restablecer acceso', row('rosa@central.bo')).click();
    await settle();
    expect(dialogElement()!.textContent).toContain('verificación en dos pasos');
    findButton('Restablecer acceso', dialogElement()!).click();
    await settle();
    http
      .expectOne(
        (req) => req.url === `${TEST_API}/admin/users/u2/reset-access` && req.method === 'POST',
      )
      .flush({ temporaryPassword: 'Tmp-Rosa-9001' });
    await settle(8);
    expectList().flush(page([SELF, userResponse({ mfaEnabled: false, mustChangePassword: true })]));
    await settle();
    expect(secret()).toBe('Tmp-Rosa-9001');
    expect(dialogElement()!.textContent).toContain('Acceso restablecido');
    findButton('Listo, ya la anoté').click();
    await settle();
    await settle();
    expect(bodyText()).not.toContain('Tmp-Rosa-9001');
    expect(bodyText()).toContain('Acceso de Rosa Quispe restablecido.');
  });
});
