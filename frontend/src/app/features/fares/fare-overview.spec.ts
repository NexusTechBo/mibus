import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { FareTableSummaryResponse } from '../../api/models/fare-table-summary-response';
import { UserRole } from '../../api/models/user-role';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import {
  bodyText,
  dialogElement,
  fareSummary,
  fareTable,
  findButton,
  LINE_105,
  page,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
} from '../../testing/panel-testing';
import { FareOverview } from './fare-overview';

const CURRENT = fareSummary({
  id: 'tarifa-2',
  version: 2,
  status: 'Published',
  state: 'Current',
  effectiveFrom: '2026-11-01T04:00:00Z',
  effectiveUntil: '2026-12-20T04:00:00Z',
  segmentCount: 3,
  publishedAt: '2026-10-30T15:00:00Z',
  publishedByName: 'Ana Rojas',
});
const SCHEDULED = fareSummary({
  id: 'tarifa-4',
  version: 4,
  status: 'Published',
  state: 'Scheduled',
  effectiveFrom: '2026-12-20T04:00:00Z',
  segmentCount: 2,
  publishedAt: '2026-12-15T15:00:00Z',
  publishedByName: 'Luis Flores',
});
const SUPERSEDED = fareSummary({
  id: 'tarifa-1',
  version: 1,
  status: 'Published',
  state: 'Superseded',
  effectiveFrom: '2026-01-01T04:00:00Z',
  effectiveUntil: '2026-11-01T04:00:00Z',
  segmentCount: 1,
  publishedAt: '2025-12-30T15:00:00Z',
  publishedByName: null,
});
const DRAFT = fareSummary({ id: 'tarifa-5', version: 5, segmentCount: 4 });

describe('FareOverview', () => {
  let http: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  function configure(role: UserRole, extra: unknown[] = []) {
    TestBed.configureTestingModule({
      providers: [...providePanelTesting(role), ...(extra as never[])],
    });
    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  }

  function expectList(pageNumber = 1): TestRequest {
    return http.expectOne(
      (req) =>
        req.url === `${TEST_API}/admin/fares` &&
        req.params.get('lineId') === LINE_105.id &&
        req.params.get('page') === String(pageNumber) &&
        req.params.get('pageSize') === '100',
    );
  }

  function expectZones(total: number) {
    const request = http.expectOne(
      (req) =>
        req.url === `${TEST_API}/admin/zones` &&
        req.params.get('status') === 'Active' &&
        req.params.get('pageSize') === '1',
    );
    request.flush(page([], total, 1, 1));
  }

  async function render(
    versions: FareTableSummaryResponse[],
    role: UserRole = 'TenantAdmin',
    zones = 2,
  ) {
    configure(role);
    TestBed.createComponent(FareOverview);
    await settle();
    if (role === 'TenantAdmin') {
      expectZones(zones);
    }
    expectList().flush(page(versions, versions.length, 1, 100));
    await settle();
  }

  afterEach(() => http.verify());

  it('filtra por la línea del selector y arma tarjetas e historial con todas las páginas', async () => {
    configure('TenantAdmin');
    TestBed.createComponent(FareOverview);
    await settle();
    expectZones(2);
    expectList(1).flush(page([SCHEDULED, CURRENT], 102, 1, 100));
    await settle();
    expectList(2).flush(page([SUPERSEDED, DRAFT], 102, 2, 100));
    await settle();

    const text = bodyText();
    expect(text).toContain('Línea 105 · Sindicato Central');
    const cards = [...document.querySelectorAll('article')].map((card) =>
      card.textContent?.replace(/\s+/g, ' ').trim(),
    );
    expect(cards[0]).toContain(
      'Vigente Versión 2 Desde el 01/11/2026 00:00 hasta el 20/12/2026 00:00 3 tramos',
    );
    expect(cards[1]).toContain('Programada Versión 4 Desde el 20/12/2026 00:00 2 tramos');
    expect(cards[2]).toContain('Borrador Versión 5 Rige al publicar 4 tramos');
    expect(text).toContain('La versión 4 está programada para regir desde el 20/12/2026 00:00');
    expect(text).toContain('primero retírela');

    const rows = [...document.querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('th, td')]
        .map((cell) => cell.textContent?.replace(/\s+/g, ' ').trim())
        .join(' | '),
    );
    expect(rows).toHaveLength(4);
    expect(rows[0]).toContain('v4 | Programada | Desde el 20/12/2026 00:00 | 2');
    expect(rows[0]).toContain('Publicada el 15/12/2026 11:00 por Luis Flores');
    expect(rows[2]).toContain('v1 | Reemplazada');
    expect(rows[2]).toContain('Publicada el 30/12/2025 11:00');
    expect(rows[2]).not.toContain(' por ');
    expect(rows[3]).toContain('v5 | Borrador | Rige al publicar | 4 | —');
    expect(queryButton('Nueva versión')).toBeNull();
    expect(
      [...document.querySelectorAll('a')].filter(
        (a) => a.textContent?.trim() === 'Continuar borrador',
      ),
    ).toHaveLength(2);
  });

  it('crea una versión nueva copiando la que elija y abre el borrador', async () => {
    await render([SCHEDULED, CURRENT, SUPERSEDED]);
    findButton('Nueva versión').click();
    await settle();
    const dialog = dialogElement()!;
    expect(dialog.textContent).toContain('Nueva versión · Línea 105');
    const radios = [...dialog.querySelectorAll<HTMLInputElement>('input[type="radio"]')];
    expect(radios).toHaveLength(4);
    expect(radios[0].checked).toBe(true);
    radios[2].click();
    await settle();
    findButton('Crear borrador', dialog).click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/fares` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({ lineId: LINE_105.id, copyFromId: 'tarifa-1' });
    create.flush(fareTable({ id: 'tarifa-5', version: 5 }));
    await settle();
    expect(dialogElement()).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/tarifas', 'tarifa-5']);
  });

  it('propone la vigente si no hay programada y puede empezar vacía', async () => {
    await render([CURRENT, SUPERSEDED]);
    findButton('Nueva versión').click();
    await settle();
    const dialog = dialogElement()!;
    const radios = [...dialog.querySelectorAll<HTMLInputElement>('input[type="radio"]')];
    expect(radios[0].checked).toBe(true);
    expect(radios[0].closest('label')?.textContent).toContain('Versión 2 · Vigente');
    radios[radios.length - 1].click();
    await settle();
    findButton('Crear borrador', dialog).click();
    await settle();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/fares` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({ lineId: LINE_105.id });
    create.flush(fareTable({ id: 'tarifa-3', version: 3 }));
    await settle();
    expect(navigate).toHaveBeenCalledWith(['/tarifas', 'tarifa-3']);
  });

  it('si otro usuario ya creó un borrador (409), lleva a ese borrador', async () => {
    await render([CURRENT]);
    findButton('Nueva versión').click();
    await settle();
    findButton('Crear borrador', dialogElement()!).click();
    await settle();
    http
      .expectOne((req) => req.url === `${TEST_API}/admin/fares` && req.method === 'POST')
      .flush(
        { type: 'conflict', detail: 'Ya existe un borrador de tarifas para esta línea.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    expect(dialogElement()).toBeNull();
    expectList().flush(page([DRAFT, CURRENT], 2, 1, 100));
    await settle();
    expect(navigate).toHaveBeenCalledWith(['/tarifas', 'tarifa-5']);
  });

  it('retira la programada explicando lo que deja de ver el pasajero', async () => {
    await render([SCHEDULED, CURRENT]);
    findButton('Retirar programada').click();
    await settle();
    const dialog = dialogElement()!;
    expect(dialog.textContent).toContain('¿Retirar la versión 4 programada?');
    expect(dialog.textContent).toContain('«Desde el 20/12/2026 00:00: nuevas tarifas.»');
    findButton('Retirar programada', dialog).click();
    await settle();
    const archive = http.expectOne(`${TEST_API}/admin/fares/tarifa-4/archive`);
    expect(archive.request.method).toBe('POST');
    archive.flush(fareTable({ id: 'tarifa-4', version: 4, status: 'Archived', state: 'Archived' }));
    await settle();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).toContain('Versión 4 retirada.');
    expectList().flush(page([{ ...SCHEDULED, status: 'Archived', state: 'Archived' }, CURRENT]));
    await settle();
    expect(queryButton('Retirar programada')).toBeNull();
    expect(bodyText()).toContain('No hay ninguna tarifa programada.');
  });

  it('muestra el 409 al retirar dentro de la confirmación', async () => {
    await render([SCHEDULED, CURRENT]);
    findButton('Retirar programada').click();
    await settle();
    findButton('Retirar programada', dialogElement()!).click();
    await settle();
    http.expectOne(`${TEST_API}/admin/fares/tarifa-4/archive`).flush(
      {
        type: 'conflict',
        detail: 'Solo se puede archivar una tarifa programada que todavía no rige.',
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.textContent).toContain(
      'Solo se puede archivar una tarifa programada que todavía no rige.',
    );
  });

  it('avisa al administrador si la central no tiene zonas', async () => {
    await render([], 'TenantAdmin', 0);
    expect(bodyText()).toContain('Primero cree las zonas tarifarias en Rutas y zonas');
    const zonesLink = [...document.querySelectorAll('a')].find(
      (link) => link.textContent?.trim() === 'Rutas y zonas',
    );
    expect(zonesLink?.getAttribute('href')).toBe('/rutas/zonas');
    expect(bodyText()).toContain('Aún no hay tarifas en la línea 105');
  });

  it('el operador ve todo sin acciones y no pide las zonas', async () => {
    await render([DRAFT, SCHEDULED, CURRENT], 'TenantOperator');
    expect(queryButton('Nueva versión')).toBeNull();
    expect(queryButton('Retirar programada')).toBeNull();
    expect(bodyText()).not.toContain('Continuar borrador');
    expect(bodyText()).not.toContain('primero retírela');
    const viewLinks = [...document.querySelectorAll('a')].filter(
      (link) => link.textContent?.trim() === 'Ver',
    );
    expect(viewLinks.map((link) => link.getAttribute('href'))).toEqual([
      '/tarifas/tarifa-2',
      '/tarifas/tarifa-4',
      '/tarifas/tarifa-5',
    ]);
  });

  it('sin líneas guía a primeros pasos', async () => {
    configure('TenantAdmin', [
      {
        provide: LineSelectionStore,
        useValue: {
          lines: signal([]),
          isLoading: signal(false),
          hasError: signal(false),
          selectedLineId: signal(null),
          selectedLine: signal(null),
          reload: () => undefined,
        },
      },
    ]);
    TestBed.createComponent(FareOverview);
    await settle();
    expectZones(0);
    expect(bodyText()).toContain('La central aún no tiene líneas');
    expect(bodyText()).toContain('Ir a primeros pasos');
  });

  it('sin línea elegida pide elegir una', async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting('TenantOperator', null) });
    http = TestBed.inject(HttpTestingController);
    TestBed.createComponent(FareOverview);
    await settle();
    expect(bodyText()).toContain('Elija una línea');
  });
});
