import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { FareTableResponse } from '../../api/models/fare-table-response';
import { UserRole } from '../../api/models/user-role';
import { RELOADED_FORM_NOTICE } from '../../shared/forms/concurrency';
import { pendingChangesGuard } from '../../shared/forms/pending-changes.guard';
import {
  bodyText,
  dialogElement,
  fareRule,
  fareTable,
  findButton,
  inputByLabel,
  page,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  typeInto,
  ZONE_CBBA,
  ZONE_QUILLA,
  ZONE_SACABA,
  zoneResponse,
} from '../../testing/panel-testing';
import { ARCHIVED_ZONE_MESSAGE, SAVED_NOTICE } from './fare-draft-editor';
import { FareTablePage } from './fare-table-page';
import { faresRoutes } from './fares.routes';

const CONFLICT = {
  type: 'concurrency-conflict',
  title: 'Conflicto',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};
const CONFLICT_STATUS = { status: 409, statusText: 'Conflict' };

describe('FareTablePage', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<FareTablePage>;

  async function render(
    table: FareTableResponse = fareTable(),
    role: UserRole = 'TenantAdmin',
    zones = [ZONE_CBBA, ZONE_QUILLA, ZONE_SACABA],
  ) {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(FareTablePage);
    fixture.componentRef.setInput('id', table.id);
    await settle();
    http.expectOne(`${TEST_API}/admin/fares/${table.id}`).flush(table);
    await settle();
    if (role === 'TenantAdmin' && table.state === 'Draft') {
      http
        .expectOne(
          (req) =>
            req.url === `${TEST_API}/admin/zones` &&
            req.params.get('status') === 'Active' &&
            req.params.get('pageSize') === '100',
        )
        .flush(page(zones.map(zoneResponse), zones.length, 1, 100));
      await settle();
    }
  }

  function cell(label: string): HTMLInputElement {
    const input = document.querySelector<HTMLInputElement>(`input[aria-label="${label}"]`);
    if (!input) {
      throw new Error(`No se encontró la celda "${label}"`);
    }
    return input;
  }

  async function typeCell(label: string, value: string) {
    const input = cell(label);
    input.value = value;
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new Event('blur'));
    await settle();
  }

  function rowLabels(): string[] {
    return [...document.querySelectorAll('tr[data-tramo] th')].map(
      (th) => th.querySelector('span')?.textContent?.trim() ?? '',
    );
  }

  function expectUpdate(): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/admin/fares/tarifa-3` && req.method === 'PUT',
    );
  }

  function publishButton(): HTMLButtonElement {
    return findButton('Publicar');
  }

  afterEach(() => {
    http.verify();
    vi.restoreAllMocks();
  });

  it('muestra el borrador por filas de tramo con la vista del pasajero', async () => {
    await render();
    expect(bodyText()).toContain('Tarifas · Línea 105');
    expect(bodyText()).toContain('Versión 3 Borrador');
    expect(rowLabels()).toEqual([
      'Dentro de Cochabamba',
      'Cochabamba ↔ Quillacollo',
      'Dentro de Quillacollo',
    ]);
    expect(cell('General, Dentro de Cochabamba').value).toBe('3,00');
    expect(cell('Estudiante, Cochabamba ↔ Quillacollo').value).toBe('');
    expect(
      document.querySelector('input[aria-label="Adulto mayor, Dentro de Cochabamba"]'),
    ).toBeNull();
    expect(bodyText()).toContain('Bs 1,50 (con descuento)');
    expect(bodyText()).toContain('Así lo ve el pasajero');
    expect(bodyText()).toContain('Adulto mayor: 50 % menos que la General.');
    expect(publishButton().disabled).toBe(false);
  });

  it('agregar una zona genera sus tramos y quitarla los quita', async () => {
    await render();
    typeInto(inputByLabel('Agregar zona'), ZONE_SACABA.id);
    await settle();
    expect(rowLabels()).toEqual([
      'Dentro de Cochabamba',
      'Cochabamba ↔ Quillacollo',
      'Cochabamba ↔ Sacaba',
      'Dentro de Quillacollo',
      'Quillacollo ↔ Sacaba',
      'Dentro de Sacaba',
    ]);
    expect(publishButton().disabled).toBe(true);
    expect(bodyText()).toContain('Guarde los cambios antes de publicar');
    (document.querySelector('[aria-label="Quitar zona Quillacollo"]') as HTMLButtonElement).click();
    await settle();
    expect(rowLabels()).toEqual([
      'Dentro de Cochabamba',
      'Cochabamba ↔ Sacaba',
      'Dentro de Sacaba',
    ]);
  });

  it('quita un tramo y lo restaura vacío', async () => {
    await render();
    (
      document.querySelector(
        '[aria-label="Quitar tramo Cochabamba ↔ Quillacollo"]',
      ) as HTMLButtonElement
    ).click();
    await settle();
    expect(rowLabels()).not.toContain('Cochabamba ↔ Quillacollo');
    findButton('Restaurar tramos (1)').click();
    await settle();
    expect(rowLabels()).toContain('Cochabamba ↔ Quillacollo');
    expect(cell('General, Cochabamba ↔ Quillacollo').value).toBe('');
    expect(queryButton('Restaurar tramos (1)')).toBeNull();
  });

  it('marca los tramos que usan una zona archivada', async () => {
    await render(fareTable(), 'TenantAdmin', [ZONE_CBBA]);
    const marked = [...document.querySelectorAll('tr[data-tramo]')]
      .filter((row) => row.textContent?.includes(ARCHIVED_ZONE_MESSAGE))
      .map((row) => row.querySelector('th span')?.textContent?.trim());
    expect(marked).toEqual(['Cochabamba ↔ Quillacollo', 'Dentro de Quillacollo']);
    expect(bodyText()).toContain('Quillacollo (archivada)');
  });

  it('avisa que primero hay que crear zonas', async () => {
    await render(fareTable({ rules: [] }), 'TenantAdmin', []);
    expect(bodyText()).toContain('Primero cree las zonas tarifarias en Rutas y zonas');
    const zonesLink = [...document.querySelectorAll('a')].find(
      (link) => link.textContent?.trim() === 'Rutas y zonas',
    );
    expect(zonesLink?.getAttribute('href')).toBe('/rutas/zonas');
    expect(bodyText()).toContain('Agregue zonas para crear los tramos.');
  });

  it('guarda con el rowVersion y se queda con el nuevo', async () => {
    await render();
    await typeCell('General, Dentro de Cochabamba', '3,5');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    findButton('Guardar borrador').click();
    await settle();
    const first = expectUpdate();
    expect(first.request.body.rowVersion).toBe(11);
    expect(first.request.body.effectiveFrom).toBeNull();
    expect(first.request.body.rules[0]).toEqual({
      originZoneId: ZONE_CBBA.id,
      destinationZoneId: ZONE_CBBA.id,
      category: 'General',
      amountCents: 350,
    });
    const saved = fareTable({
      rowVersion: 12,
      warnings: [{ code: 'no-published-routes', message: 'La línea no tiene rutas publicadas.' }],
      rules: fareTable().rules.map((rule) =>
        rule.originZoneId === ZONE_CBBA.id &&
        rule.destinationZoneId === ZONE_CBBA.id &&
        rule.category === 'General'
          ? { ...rule, amountCents: 350 }
          : rule,
      ),
    });
    first.flush(saved);
    await settle();
    expect(bodyText()).toContain(SAVED_NOTICE);
    expect(bodyText()).toContain('La línea no tiene rutas publicadas.');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    expect(publishButton().disabled).toBe(false);

    await typeCell('Estudiante, Cochabamba ↔ Quillacollo', '2');
    findButton('Guardar borrador').click();
    await settle();
    const second = expectUpdate();
    expect(second.request.body.rowVersion).toBe(12);
    second.flush({ ...saved, rowVersion: 13 });
    await settle();
  });

  it('conserva lo que se escribe mientras se guarda y lo deja pendiente', async () => {
    await render();
    await typeCell('General, Dentro de Cochabamba', '3,50');
    findButton('Guardar borrador').click();
    await settle();
    const update = expectUpdate();
    await typeCell('General, Dentro de Quillacollo', '3,10');
    update.flush(
      fareTable({
        rowVersion: 12,
        rules: fareTable().rules.map((rule) =>
          rule.originZoneId === ZONE_CBBA.id &&
          rule.destinationZoneId === ZONE_CBBA.id &&
          rule.category === 'General'
            ? { ...rule, amountCents: 350 }
            : rule,
        ),
      }),
    );
    await settle();
    expect(bodyText()).toContain(SAVED_NOTICE);
    expect(cell('General, Dentro de Cochabamba').value).toBe('3,50');
    expect(cell('General, Dentro de Quillacollo').value).toBe('3,10');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    expect(publishButton().disabled).toBe(true);
    findButton('Guardar borrador').click();
    await settle();
    const second = expectUpdate();
    expect(second.request.body.rowVersion).toBe(12);
    expect(second.request.body.rules).toContainEqual({
      originZoneId: ZONE_QUILLA.id,
      destinationZoneId: ZONE_QUILLA.id,
      category: 'General',
      amountCents: 310,
    });
    second.flush(fareTable({ rowVersion: 13 }));
    await settle();
  });

  it('si el borrador ya se publicó (409 conflict) vuelve a cargar y pasa a solo lectura', async () => {
    await render();
    await typeCell('General, Dentro de Cochabamba', '3,50');
    findButton('Guardar borrador').click();
    await settle();
    expectUpdate().flush(
      {
        type: 'conflict',
        detail: 'Solo se puede modificar o eliminar una tarifa en borrador.',
      },
      CONFLICT_STATUS,
    );
    await settle();
    expect(bodyText()).toContain('Solo se puede modificar o eliminar una tarifa en borrador.');
    findButton('Volver a cargar').click();
    await settle();
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    http.expectOne(`${TEST_API}/admin/fares/tarifa-3`).flush(
      fareTable({
        status: 'Published',
        state: 'Current',
        effectiveFrom: '2026-12-16T15:00:00Z',
        publishedAt: '2026-12-16T15:00:00Z',
        publishedByName: 'Luis Flores',
      }),
    );
    await settle();
    expect(bodyText()).toContain('Versión 3 Vigente');
    expect(bodyText()).toContain('por Luis Flores');
    expect(document.querySelector('app-money-field')).toBeNull();
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
  });

  it('programa la vigencia en hora de La Paz y valida que sea futura', async () => {
    await render();
    const scheduled = document.querySelector<HTMLInputElement>(
      'input[type="radio"][value="scheduled"]',
    )!;
    scheduled.click();
    await settle();
    expect(inputByLabel('Hora').value).toBe('00:00');
    typeInto(inputByLabel('Fecha'), '2020-01-01');
    await settle();
    findButton('Guardar borrador').click();
    await settle();
    expect(bodyText()).toContain('Elija una fecha y hora futuras');
    http.expectNone((req) => req.method === 'PUT');
    const nextYear = new Date().getUTCFullYear() + 1;
    typeInto(inputByLabel('Fecha'), `${nextYear}-01-15`);
    await settle();
    findButton('Guardar borrador').click();
    await settle();
    const update = expectUpdate();
    expect(update.request.body.effectiveFrom).toBe(`${nextYear}-01-15T04:00:00.000Z`);
    update.flush(fareTable({ effectiveFrom: `${nextYear}-01-15T04:00:00Z`, rowVersion: 12 }));
    await settle();
  });

  it('no guarda con montos inválidos', async () => {
    await render();
    await typeCell('General, Dentro de Cochabamba', 'tres');
    findButton('Guardar borrador').click();
    await settle();
    expect(bodyText()).toContain('Hay montos con errores. Corríjalos antes de guardar.');
    await typeCell('General, Dentro de Cochabamba', '150');
    expect(bodyText()).toContain('El monto debe ser de Bs 0,01 a Bs 100,00.');
    http.expectNone((req) => req.method === 'PUT');
  });

  it('ante el 409 de concurrencia vuelve a cargar y combina por celda', async () => {
    await render();
    await typeCell('General, Dentro de Cochabamba', '3,50');
    findButton('Guardar borrador').click();
    await settle();
    expectUpdate().flush(CONFLICT, CONFLICT_STATUS);
    await settle();
    expect(bodyText()).toContain(CONFLICT.detail);
    findButton('Volver a cargar').click();
    await settle();
    const latest = fareTable({
      rowVersion: 15,
      rules: [
        ...fareTable().rules.map((rule) =>
          rule.originZoneId === ZONE_QUILLA.id && rule.category === 'General'
            ? { ...rule, amountCents: 250 }
            : rule,
        ),
        fareRule(ZONE_CBBA, ZONE_SACABA, 'General', 500),
      ],
    });
    http.expectOne(`${TEST_API}/admin/fares/tarifa-3`).flush(latest);
    await settle();
    expect(bodyText()).toContain(RELOADED_FORM_NOTICE);
    expect(cell('General, Dentro de Cochabamba').value).toBe('3,50');
    expect(cell('General, Dentro de Quillacollo').value).toBe('2,50');
    expect(cell('General, Cochabamba ↔ Sacaba').value).toBe('5,00');
    expect(publishButton().disabled).toBe(true);
    findButton('Guardar borrador').click();
    await settle();
    const retry = expectUpdate();
    expect(retry.request.body.rowVersion).toBe(15);
    retry.flush({ ...latest, rowVersion: 16 });
    await settle();
  });

  it('lleva los errores 400 a su celda según el orden enviado', async () => {
    await render();
    findButton('Guardar borrador').click();
    await settle();
    expectUpdate().flush(
      {
        title: 'Hay datos inválidos.',
        errors: {
          'rules[3].amountCents': ['El monto debe ser mayor a cero.'],
          'categories[2].discountPercent': ['El descuento debe estar entre 1 % y 100 %.'],
        },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();
    const studentCell = cell('Estudiante, Cochabamba ↔ Quillacollo');
    expect(studentCell.getAttribute('aria-invalid')).toBe('true');
    expect(studentCell.closest('td')?.textContent).toContain('El monto debe ser mayor a cero.');
    expect(bodyText()).toContain('El descuento debe estar entre 1 % y 100 %.');
    expect(bodyText()).toContain('Revise los montos y tramos marcados.');
    await typeCell('Estudiante, Cochabamba ↔ Quillacollo', '3');
    expect(studentCell.getAttribute('aria-invalid')).toBe('false');
  });

  it('avisa antes de salir o recargar con cambios sin guardar', async () => {
    await render();
    const quiet = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(quiet);
    expect(quiet.defaultPrevented).toBe(false);
    await typeCell('General, Dentro de Quillacollo', '3');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    const leaving = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(leaving);
    expect(leaving.defaultPrevented).toBe(true);
  });

  it('elimina el borrador con su rowVersion y vuelve a tarifas', async () => {
    await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    await typeCell('General, Dentro de Quillacollo', '3');
    findButton('Eliminar borrador').click();
    await settle();
    const dialog = dialogElement()!;
    expect(dialog.textContent).toContain('¿Eliminar el borrador (versión 3)?');
    findButton('Eliminar borrador', dialog).click();
    await settle();
    const remove = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/fares/tarifa-3` && req.method === 'DELETE',
    );
    expect(remove.request.params.get('rowVersion')).toBe('11');
    remove.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    await settle();
    expect(navigate).toHaveBeenCalledWith(['/tarifas']);
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
  });

  it('el 409 al eliminar ofrece volver a cargar', async () => {
    await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    findButton('Eliminar borrador').click();
    await settle();
    findButton('Eliminar borrador', dialogElement()!).click();
    await settle();
    http.expectOne((req) => req.method === 'DELETE').flush(CONFLICT, CONFLICT_STATUS);
    await settle();
    expect(dialogElement()!.textContent).toContain(CONFLICT.detail);
    findButton('Volver a cargar', dialogElement()!).click();
    await settle();
    http.expectOne(`${TEST_API}/admin/fares/tarifa-3`).flush(fareTable({ rowVersion: 20 }));
    await settle();
    expect(dialogElement()).toBeNull();
    findButton('Eliminar borrador').click();
    await settle();
    findButton('Eliminar borrador', dialogElement()!).click();
    await settle();
    const retry = http.expectOne((req) => req.method === 'DELETE');
    expect(retry.request.params.get('rowVersion')).toBe('20');
    retry.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    await settle();
    expect(navigate).toHaveBeenCalledWith(['/tarifas']);
  });

  it('al publicar pasa a la vista de solo lectura con el aviso', async () => {
    await render();
    publishButton().click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/fares` && req.method === 'GET')
      .flush(page([], 0, 1, 100));
    await settle();
    findButton('Publicar', dialogElement()!).click();
    await settle();
    const publish = http.expectOne(`${TEST_API}/admin/fares/tarifa-3/publish`);
    expect(publish.request.body).toEqual({ rowVersion: 11 });
    const published = fareTable({
      status: 'Published',
      state: 'Current',
      effectiveFrom: '2026-12-16T15:00:00Z',
      publishedAt: '2026-12-16T15:00:00Z',
      publishedByName: 'Ana Rojas',
    });
    publish.flush({ fareTable: published, warnings: [] });
    await settle();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).toContain('Versión 3 publicada: ya está vigente.');
    expect(bodyText()).toContain('en hasta 5 min');
    expect(bodyText()).toContain('Publicada el 16/12/2026 11:00 por Ana Rojas');
    expect(queryButton('Guardar borrador')).toBeNull();
    expect(document.querySelector('app-money-field')).toBeNull();
  });

  it('el operador ve la tarifa en solo lectura y no pide las zonas', async () => {
    await render(fareTable(), 'TenantOperator');
    expect(bodyText()).toContain('Versión 3 Borrador');
    expect(bodyText()).toContain(
      'Este borrador lo edita y publica el administrador de la central.',
    );
    expect(bodyText()).toContain('50 % de descuento sobre la General');
    expect(document.querySelector('input')).toBeNull();
    expect(queryButton('Guardar borrador')).toBeNull();
    expect(queryButton('Publicar')).toBeNull();
    expect(queryButton('Eliminar borrador')).toBeNull();
    expect(bodyText()).toContain('Dentro de Cochabamba Bs 3,00 Bs 2,00 Bs 1,50');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
  });

  it('el administrador ve una tarifa publicada en solo lectura', async () => {
    await render(
      fareTable({
        id: 'tarifa-2',
        version: 2,
        status: 'Published',
        state: 'Superseded',
        effectiveFrom: '2026-11-01T04:00:00Z',
        effectiveUntil: '2026-12-01T04:00:00Z',
        publishedAt: '2026-10-30T15:00:00Z',
        publishedByName: 'Luis Flores',
      }),
    );
    expect(bodyText()).toContain('Versión 2 Reemplazada');
    expect(bodyText()).toContain('Desde el 01/11/2026 00:00 hasta el 01/12/2026 00:00');
    expect(bodyText()).toContain('Publicada el 30/10/2026 11:00 por Luis Flores');
    expect(document.querySelector('input')).toBeNull();
  });
});

describe('faresRoutes', () => {
  it('protege la tarifa con el guard de cambios pendientes', () => {
    const route = faresRoutes.find((item) => item.path === ':id');
    expect(route?.canDeactivate).toEqual([pendingChangesGuard]);
  });
});
