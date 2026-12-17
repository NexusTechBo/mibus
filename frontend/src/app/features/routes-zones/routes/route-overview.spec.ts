import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouteSummaryResponse } from '../../../api/models/route-summary-response';
import { LineSelectionStore } from '../../../core/lines/line-selection.store';
import { MAP_ADAPTER_FACTORY } from '../../../shared/map/map-adapter';
import { FakeMapAdapter } from '../../../testing/fake-map-adapter';
import {
  bodyText,
  findButton,
  LINE_105,
  LINE_210,
  page,
  providePanelTesting,
  routeResponse,
  routeSummary,
  settle,
  TEST_API,
} from '../../../testing/panel-testing';
import { RouteOverview } from './route-overview';

const OUTBOUND_V1 = routeSummary({
  id: 'ruta-ida-1',
  version: 1,
  status: 'Published',
  lengthM: 12_340,
  landmarkCount: 8,
  publishedAt: '2026-12-01T15:00:00Z',
  publishedByName: 'Ana Rojas',
});
const OUTBOUND_V0 = routeSummary({
  id: 'ruta-ida-0',
  version: 0,
  status: 'Archived',
  publishedAt: '2026-11-01T15:00:00Z',
});
const INBOUND_DRAFT = routeSummary({
  id: 'ruta-vuelta-1',
  direction: 'Inbound',
  version: 1,
  landmarkCount: 1,
});

interface LineFeature {
  properties: { direction: string };
}

describe('RouteOverview', () => {
  let http: HttpTestingController;
  let adapter: FakeMapAdapter;
  let navigate: ReturnType<typeof vi.spyOn>;

  function configure(extra: unknown[] = [], line = LINE_105) {
    adapter = new FakeMapAdapter();
    TestBed.configureTestingModule({
      providers: [...providePanelTesting('TenantAdmin', line, adapter), ...(extra as never[])],
    });
    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  }

  function expectList(pageNumber = 1): TestRequest {
    return http.expectOne(
      (req) =>
        req.url === `${TEST_API}/admin/routes` &&
        req.params.get('lineId') === LINE_105.id &&
        req.params.get('page') === String(pageNumber) &&
        req.params.get('pageSize') === '100' &&
        !req.params.has('status'),
    );
  }

  function card(direction: string): HTMLElement {
    return document.querySelector(`article[data-direction="${direction}"]`) as HTMLElement;
  }

  async function render(routes: RouteSummaryResponse[]) {
    configure();
    TestBed.createComponent(RouteOverview);
    await settle();
    expectList().flush(page(routes, routes.length, 1, 100));
    await settle(6);
  }

  afterEach(() => http.verify());

  it('arma las tarjetas, el historial con dos páginas y el mapa con las publicadas', async () => {
    configure();
    TestBed.createComponent(RouteOverview);
    await settle();
    const all = [OUTBOUND_V1, OUTBOUND_V0, INBOUND_DRAFT];
    expectList(1).flush(page([OUTBOUND_V1, OUTBOUND_V0], 101, 1, 100));
    await settle();
    expectList(2).flush(page([INBOUND_DRAFT], 101, 2, 100));
    await settle(6);
    http
      .expectOne(`${TEST_API}/admin/routes/ruta-ida-1`)
      .flush(routeResponse({ id: 'ruta-ida-1', status: 'Published' }));
    await settle(6);

    const outbound = card('Outbound').textContent!.replace(/\s+/g, ' ');
    expect(outbound).toContain('Versión 1 publicada');
    expect(outbound).toContain('12,3 km · 8 puntos de referencia');
    expect(outbound).toContain('Publicada el 01/12/2026 11:00 por Ana Rojas');
    expect(findButton('Nueva versión', card('Outbound'))).toBeTruthy();

    const inbound = card('Inbound').textContent!.replace(/\s+/g, ' ');
    expect(inbound).toContain('Sin recorrido publicado');
    expect(inbound).toContain('Borrador: versión 1');
    expect(card('Inbound').querySelector('a')?.getAttribute('href')).toBe(
      '/rutas/recorridos/ruta-vuelta-1',
    );

    const rows = [...document.querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('th, td')].map((cell) => cell.textContent!.trim()).join(' | '),
    );
    expect(rows).toHaveLength(all.length);
    expect(rows[0]).toContain('v1 | Ida | Publicada | 12,3 km | 8 | Publicada el');
    expect(rows[1]).toContain('v0 | Ida | Archivada');
    expect(rows[2]).toContain('v1 | Vuelta | Borrador');

    const routes = adapter.sources.get('routes') as { features: LineFeature[] };
    expect(routes.features.map((feature) => feature.properties.direction)).toEqual(['Outbound']);
    expect(adapter.layers).toContain('routes-inbound');
    expect(adapter.fitted).toHaveLength(1);
  });

  it('al cambiar de línea dibuja solo en el mapa nuevo', async () => {
    const adapters: FakeMapAdapter[] = [];
    configure([
      {
        provide: MAP_ADAPTER_FACTORY,
        useValue: () => {
          const created = new FakeMapAdapter();
          adapters.push(created);
          return Promise.resolve(created);
        },
      },
    ]);
    TestBed.createComponent(RouteOverview);
    await settle();
    expectList().flush(page([OUTBOUND_V1], 1, 1, 100));
    await settle(6);
    http
      .expectOne(`${TEST_API}/admin/routes/ruta-ida-1`)
      .flush(routeResponse({ id: 'ruta-ida-1', status: 'Published' }));
    await settle(6);
    const first = adapters[0];
    expect(first.sources.has('routes')).toBe(true);
    const updatesBefore = first.sourceUpdates.length;

    const store = TestBed.inject(LineSelectionStore) as unknown as {
      selectedLineId: ReturnType<typeof signal<string | null>>;
      selectedLine: ReturnType<typeof signal<unknown>>;
    };
    store.selectedLineId.set(LINE_210.id);
    store.selectedLine.set(LINE_210);
    await settle(6);
    http
      .expectOne(
        (req) => req.url === `${TEST_API}/admin/routes` && req.params.get('lineId') === LINE_210.id,
      )
      .flush(page([], 0, 1, 100));
    await settle(8);

    expect(first.destroyed).toBe(true);
    expect(first.sourceUpdates).toHaveLength(updatesBefore);
    expect(adapters).toHaveLength(2);
    const routes = adapters[1].sources.get('routes') as { features: LineFeature[] };
    expect(routes.features).toEqual([]);
  });

  it('sin recorridos ofrece crear la ida y la vuelta', async () => {
    await render([]);
    expect(bodyText()).toContain('Aún no hay recorridos en la línea 105');
    expect(card('Outbound').querySelector('a')?.getAttribute('href')).toBe(
      '/rutas/recorridos/nueva?linea=linea-105&sentido=ida',
    );
    expect(card('Inbound').querySelector('a')?.textContent?.trim()).toBe('Crear la vuelta');
  });

  it('crea una versión nueva desde la publicada y abre el borrador', async () => {
    await render([OUTBOUND_V1]);
    http.expectOne(`${TEST_API}/admin/routes/ruta-ida-1`).flush(routeResponse());
    await settle();
    findButton('Nueva versión', card('Outbound')).click();
    await settle();
    http
      .expectOne(
        (req) => req.url === `${TEST_API}/admin/routes/ruta-ida-1/draft` && req.method === 'POST',
      )
      .flush(routeResponse({ id: 'ruta-ida-2' }));
    await settle();
    expect(navigate).toHaveBeenCalledWith(['/rutas/recorridos', 'ruta-ida-2']);
  });

  it('si otra persona ya creó el borrador (409), lleva a ese borrador', async () => {
    await render([OUTBOUND_V1]);
    http.expectOne(`${TEST_API}/admin/routes/ruta-ida-1`).flush(routeResponse());
    await settle();
    findButton('Nueva versión', card('Outbound')).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/routes/ruta-ida-1/draft`)
      .flush(
        { type: 'conflict', detail: 'Ya existe un borrador de la ida de esta línea.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    const lookup = http.expectOne(
      (req) =>
        req.url === `${TEST_API}/admin/routes` &&
        req.params.get('direction') === 'Outbound' &&
        req.params.get('status') === 'Draft',
    );
    lookup.flush(page([routeSummary({ id: 'ruta-ida-9', version: 9 })], 1, 1, 1));
    await settle();
    expect(navigate).toHaveBeenCalledWith(['/rutas/recorridos', 'ruta-ida-9']);
  });

  it('sin líneas guía a primeros pasos', async () => {
    configure([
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
    TestBed.createComponent(RouteOverview);
    await settle();
    expect(bodyText()).toContain('La central aún no tiene líneas');
    expect(bodyText()).toContain('Ir a primeros pasos');
  });

  it('sin línea elegida pide elegir una', async () => {
    configure([], null as never);
    TestBed.createComponent(RouteOverview);
    await settle();
    expect(bodyText()).toContain('Elija una línea');
  });
});
