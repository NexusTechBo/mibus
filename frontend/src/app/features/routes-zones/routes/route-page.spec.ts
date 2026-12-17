import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { RouteResponse } from '../../../api/models/route-response';
import { RouteSummaryResponse } from '../../../api/models/route-summary-response';
import { RELOADED_FORM_NOTICE } from '../../../shared/forms/concurrency';
import { pendingChangesGuard } from '../../../shared/forms/pending-changes.guard';
import { LineShape, LngLat } from '../../../shared/map/geojson';
import { FakeDrawController } from '../../../testing/fake-draw-controller';
import { MAP_ADAPTER_FACTORY } from '../../../shared/map/map-adapter';
import { FakeMapAdapter } from '../../../testing/fake-map-adapter';
import {
  bodyText,
  dialogElement,
  findButton,
  LINE_105,
  page,
  providePanelTesting,
  queryButton,
  ROUTE_LINE,
  routeResponse,
  routeSummary,
  settle,
  shiftDetailResponse,
  shiftSummary,
  shiftTrack,
  TEST_API,
  typeInto,
  ZONE_CBBA,
  zoneResponse,
} from '../../../testing/panel-testing';
import { routesZonesRoutes } from '../routes-zones.routes';
import { CREATED_ROUTE_NOTICE, RoutePage } from './route-page';
import {
  DISCARD_ROUTE_MESSAGE,
  READ_ONLY_ROUTE_NOTICE,
  REDRAW_ROUTE_MESSAGE,
  ROUTE_LOAD_FAILED_MESSAGE,
  SAVED_ROUTE_NOTICE,
} from './route-editor';

const DRAFT = routeResponse();
const PUBLISHED_OUT = routeSummary({
  id: 'ruta-ida-1',
  version: 1,
  status: 'Published',
  publishedAt: '2026-12-01T15:00:00Z',
  publishedByName: 'Ana Rojas',
});
const INBOUND_LINE: LngLat[] = [
  [-66.155, -17.3905],
  [-66.162, -17.3905],
  [-66.17, -17.3905],
];
const INBOUND = routeSummary({
  id: 'ruta-vuelta-1',
  direction: 'Inbound',
  version: 1,
  status: 'Published',
  publishedAt: '2026-12-01T15:00:00Z',
});
const INBOUND_ROUTE = routeResponse({
  id: 'ruta-vuelta-1',
  direction: 'Inbound',
  version: 1,
  status: 'Published',
  geometry: { type: 'LineString', coordinates: INBOUND_LINE },
  landmarks: [
    {
      id: 'punto-v1',
      name: 'Terminal',
      point: { type: 'Point', coordinates: [-66.156, -17.3906] },
      progressM: 100,
    },
    {
      id: 'punto-v2',
      name: 'Plaza Colón',
      point: { type: 'Point', coordinates: [-66.168, -17.3906] },
      progressM: 1400,
    },
  ],
});
const NEW_LINE: LngLat[] = [
  [-66.17, -17.395],
  [-66.165, -17.395],
  [-66.16, -17.395],
];
const CONFLICT = {
  type: 'concurrency-conflict',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};
const CONFLICT_STATUS = { status: 409, statusText: 'Conflict' };

function line(positions: LngLat[]): LineShape {
  return { type: 'LineString', coordinates: positions };
}

describe('RoutePage', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<RoutePage>;
  let adapter: FakeMapAdapter;
  let adapters: FakeMapAdapter[] = [];
  let freshMaps = false;
  let pendingMaps: (() => void)[] = [];
  let navigate: ReturnType<typeof vi.spyOn>;
  const originalMatchMedia = window.matchMedia;
  let screenIsWide = true;
  let screenListeners: ((event: { matches: boolean }) => void)[] = [];

  function setScreen(wide: boolean): void {
    screenIsWide = wide;
    screenListeners = [];
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: (query: string) => ({
        get matches() {
          return screenIsWide;
        },
        media: query,
        onchange: null,
        addListener: (listener: (event: { matches: boolean }) => void) =>
          screenListeners.push(listener),
        removeListener: () => undefined,
        addEventListener: (_type: string, listener: (event: { matches: boolean }) => void) =>
          screenListeners.push(listener),
        removeEventListener: () => undefined,
        dispatchEvent: () => false,
      }),
    });
  }

  async function resizeScreen(wide: boolean): Promise<void> {
    screenIsWide = wide;
    for (const listener of screenListeners) {
      listener({ matches: wide });
    }
    await new Promise((resolve) => setTimeout(resolve, 10));
    await settle(6);
  }

  function configure(wide: boolean): void {
    setScreen(wide);
    adapter = new FakeMapAdapter();
    TestBed.configureTestingModule({
      providers: providePanelTesting('TenantAdmin', LINE_105, adapter),
    });
    adapters = [];
    pendingMaps = [];
    if (freshMaps) {
      TestBed.overrideProvider(MAP_ADAPTER_FACTORY, {
        useValue: () => {
          const first = adapters.length === 0;
          const created = first ? adapter : new FakeMapAdapter();
          adapters.push(created);
          return first
            ? Promise.resolve(created)
            : new Promise<FakeMapAdapter>((resolve) => pendingMaps.push(() => resolve(created)));
        },
      });
    }
    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  }

  async function flushContext(
    summaries: RouteSummaryResponse[],
    routes: RouteResponse[] = [],
  ): Promise<void> {
    http
      .expectOne(
        (req) =>
          req.url === `${TEST_API}/admin/routes` &&
          req.params.get('lineId') === LINE_105.id &&
          req.params.get('pageSize') === '100',
      )
      .flush(page(summaries, summaries.length, 1, 100));
    http
      .expectOne(
        (req) =>
          req.url === `${TEST_API}/admin/zones` &&
          req.params.get('status') === 'Active' &&
          req.params.get('pageSize') === '100',
      )
      .flush(page([zoneResponse(ZONE_CBBA)], 1, 1, 100));
    await settle();
    for (const route of routes) {
      http.expectOne(`${TEST_API}/admin/routes/${route.id}`).flush(route);
    }
    await settle(8);
  }

  async function renderRoute(
    route: RouteResponse = DRAFT,
    options: {
      wide?: boolean;
      summaries?: RouteSummaryResponse[];
      routes?: RouteResponse[];
    } = {},
  ): Promise<void> {
    configure(options.wide ?? true);
    fixture = TestBed.createComponent(RoutePage);
    fixture.componentRef.setInput('id', route.id);
    await settle();
    http.expectOne(`${TEST_API}/admin/routes/${route.id}`).flush(route);
    await settle();
    await flushContext(
      options.summaries ?? [routeSummary(), PUBLISHED_OUT, INBOUND],
      options.routes ?? [INBOUND_ROUTE, routeResponse({ id: 'ruta-ida-1', status: 'Published' })],
    );
  }

  async function renderNew(summaries: RouteSummaryResponse[] = [INBOUND]): Promise<void> {
    configure(true);
    fixture = TestBed.createComponent(RoutePage);
    fixture.componentRef.setInput('linea', LINE_105.id);
    fixture.componentRef.setInput('sentido', 'ida');
    await settle();
    await flushContext(
      summaries,
      summaries.some((summary) => summary.id === INBOUND.id) ? [INBOUND_ROUTE] : [],
    );
  }

  function drawing(): FakeDrawController {
    const controller = adapter.drawing;
    if (!controller) {
      throw new Error('No se empezó a dibujar');
    }
    return controller;
  }

  function rows(): HTMLElement[] {
    return [...document.querySelectorAll<HTMLElement>('[data-landmark-row]')];
  }

  function nameInput(index: number): HTMLInputElement {
    return document.getElementById(`punto-nombre-${index}`) as HTMLInputElement;
  }

  function landmarkNames(): string[] {
    return rows().map((_, index) => nameInput(index).value);
  }

  function expectUpdate(): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/admin/routes/ruta-ida-2` && req.method === 'PUT',
    );
  }

  async function save(): Promise<void> {
    findButton('Guardar borrador').click();
    await settle();
  }

  async function finishLoadingMaps(): Promise<void> {
    expect(document.body.textContent).toContain('Cargando el mapa…');
    for (const resolve of pendingMaps.splice(0)) {
      resolve();
    }
    await settle(8);
  }

  async function chooseFile(name: string, text: string): Promise<void> {
    const input = fixture.nativeElement.querySelector('input[type="file"]') as HTMLInputElement;
    Object.defineProperty(input, 'files', {
      configurable: true,
      value: [new File([text], name)],
    });
    input.dispatchEvent(new Event('change'));
    await new Promise((resolve) => setTimeout(resolve, 0));
    await settle(6);
  }

  afterEach(() => {
    freshMaps = false;
    http.verify();
    vi.restoreAllMocks();
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: originalMatchMedia,
    });
  });

  describe('editor del borrador', () => {
    it('carga la línea en Terra Draw sin snapping y muestra la vuelta y la referencia', async () => {
      await renderRoute();
      expect(bodyText()).toContain('Línea 105 · Ida');
      expect(bodyText()).toContain('Versión 2 Borrador');
      const controller = drawing();
      expect(controller.loads[0]).toEqual([line(ROUTE_LINE)]);
      expect(controller.mode).toBe('select');
      expect(controller.options.snapTargets).toBeUndefined();
      expect(landmarkNames()).toEqual(['Plaza Colón', 'La Cancha']);
      expect(
        fixture.nativeElement.querySelector('[data-testid="route-measure"]').textContent,
      ).toContain('Largo aproximado: 1,6 km · 4 puntos');
      const sources = (id: string) =>
        (adapter.sources.get(id) as { features: unknown[] }).features.length;
      expect(sources('route-opposite')).toBe(1);
      expect(sources('route-reference')).toBe(1);
      expect(sources('route-zones')).toBe(0);
      expect(sources('route-landmarks')).toBe(2);
      expect(sources('route')).toBe(0);
      expect(queryButton('Importar desde una vuelta')).not.toBeNull();
      expect(findButton('Publicar').disabled).toBe(false);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    });

    it('guarda con el rowVersion y se queda con el nuevo', async () => {
      await renderRoute();
      typeInto(nameInput(1), 'Mercado La Cancha');
      await settle();
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
      expect(findButton('Publicar').disabled).toBe(true);
      expect(bodyText()).toContain('Guarde los cambios antes de publicar');

      await save();
      const update = expectUpdate();
      expect(update.request.body).toEqual({
        geometry: { type: 'LineString', coordinates: ROUTE_LINE },
        landmarks: [
          { name: 'Plaza Colón', point: { type: 'Point', coordinates: [-66.168, -17.3901] } },
          {
            name: 'Mercado La Cancha',
            point: { type: 'Point', coordinates: [-66.158, -17.3899] },
          },
        ],
        rowVersion: 31,
      });
      const saved = routeResponse({
        rowVersion: 40,
        landmarks: [DRAFT.landmarks[0], { ...DRAFT.landmarks[1], name: 'Mercado La Cancha' }],
      });
      update.flush(saved);
      await settle();
      expect(bodyText()).toContain(SAVED_ROUTE_NOTICE);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(false);

      drawing().emitChange(line(NEW_LINE));
      await settle();
      await save();
      const second = expectUpdate();
      expect(second.request.body.rowVersion).toBe(40);
      expect(second.request.body.geometry.coordinates).toEqual(NEW_LINE);
      second.flush(routeResponse({ rowVersion: 41, geometry: line(NEW_LINE) }));
      await settle();
    });

    it('ante el 409 de concurrencia vuelve a cargar y combina geometría y puntos', async () => {
      await renderRoute();
      drawing().emitChange(line(NEW_LINE));
      await settle();
      await save();
      expectUpdate().flush(CONFLICT, CONFLICT_STATUS);
      await settle();
      expect(bodyText()).toContain(CONFLICT.detail);

      findButton('Volver a cargar').click();
      await settle();
      http.expectOne(`${TEST_API}/admin/routes/ruta-ida-2`).flush(
        routeResponse({
          rowVersion: 50,
          landmarks: [{ ...DRAFT.landmarks[0], name: 'Plaza 14 de Septiembre' }],
        }),
      );
      await settle();
      expect(bodyText()).toContain(RELOADED_FORM_NOTICE);
      expect(landmarkNames()).toEqual(['Plaza 14 de Septiembre']);
      expect(drawing().loads).toHaveLength(1);

      await save();
      const retry = expectUpdate();
      expect(retry.request.body.rowVersion).toBe(50);
      expect(retry.request.body.geometry.coordinates).toEqual(NEW_LINE);
      expect(retry.request.body.landmarks).toHaveLength(1);
      retry.flush(routeResponse({ rowVersion: 51 }));
      await settle();
    });

    it('marca en el mapa el vértice de un 400 y lleva el error del punto a su fila', async () => {
      await renderRoute();
      await save();
      expectUpdate().flush(
        {
          title: 'Datos inválidos',
          errors: {
            'geometry.coordinates[2]': ['El punto 3 de la ruta está fuera del área de servicio.'],
            'landmarks[1].point': ['El punto de referencia «La Cancha» está a 400 m de la ruta.'],
          },
        },
        { status: 400, statusText: 'Bad Request' },
      );
      await settle();
      expect(drawing().highlighted).toEqual(ROUTE_LINE[2]);
      expect(
        fixture.nativeElement.querySelector('[data-testid="route-errors"]').textContent,
      ).toContain('El punto 3 de la ruta está fuera del área de servicio.');
      expect(rows()[1].textContent).toContain('está a 400 m de la ruta');
      expect(nameInput(1).getAttribute('aria-invalid')).toBe('true');
      expect(
        fixture.nativeElement.querySelector('[data-testid="form-errors"]').textContent,
      ).toContain('Revise el recorrido y los puntos de referencia marcados.');

      drawing().emitChange(line(NEW_LINE));
      await settle();
      expect(drawing().highlighted).toBeNull();
      expect(fixture.nativeElement.querySelector('[data-testid="route-errors"]')).toBeNull();
    });

    it('ubica un punto nuevo con un clic en el mapa y lo ordena por el recorrido', async () => {
      await renderRoute();
      findButton('Agregar punto de referencia').click();
      await settle();
      expect(drawing().mode).toBe('static');
      expect(bodyText()).toContain('Haga clic en el mapa donde está el punto de referencia nuevo');

      adapter.clickMap([-66.163, -17.3902]);
      await settle();
      expect(drawing().mode).toBe('select');
      expect(adapter.mapClickHandlers.size).toBe(0);
      expect(landmarkNames()).toEqual(['Plaza Colón', '', 'La Cancha']);

      await save();
      expect(rows()[1].textContent).toContain('Ingrese el nombre del punto de referencia.');
      typeInto(nameInput(1), 'Correo');
      await settle();

      findButton('Bajar', rows()[1]).click();
      await settle();
      expect(landmarkNames()).toEqual(['Plaza Colón', 'La Cancha', 'Correo']);
      findButton('Subir', rows()[2]).click();
      await settle();
      expect(landmarkNames()).toEqual(['Plaza Colón', 'Correo', 'La Cancha']);

      findButton('Volver a ubicar', rows()[0]).click();
      await settle();
      expect(drawing().mode).toBe('static');
      adapter.clickMap([-66.1695, -17.39]);
      await settle();
      findButton('Quitar', rows()[2]).click();
      await settle();

      await save();
      const update = expectUpdate();
      expect(update.request.body.landmarks).toEqual([
        { name: 'Plaza Colón', point: { type: 'Point', coordinates: [-66.1695, -17.39] } },
        { name: 'Correo', point: { type: 'Point', coordinates: [-66.163, -17.3902] } },
      ]);
      update.flush(routeResponse({ rowVersion: 32 }));
      await settle();
    });

    it('al mover un punto o redibujar cancela la ubicación en curso', async () => {
      await renderRoute();
      findButton('Volver a ubicar', rows()[1]).click();
      await settle();
      expect(drawing().mode).toBe('static');
      expect(findButton('Subir', rows()[1]).disabled).toBe(true);
      expect(findButton('Invertir').disabled).toBe(true);
      expect(findButton('Redibujar').disabled).toBe(true);
      (
        fixture.componentInstance as unknown as {
          editor: () => { move: (i: number, o: number) => void };
        }
      )
        .editor()
        .move(1, -1);
      await settle();
      expect(landmarkNames()).toEqual(['La Cancha', 'Plaza Colón']);
      expect(adapter.mapClickHandlers.size).toBe(0);
      adapter.clickMap([-66.1695, -17.39]);
      await settle();
      await save();
      const update = expectUpdate();
      expect(
        update.request.body.landmarks.map(
          (item: { point: { coordinates: number[] } }) => item.point.coordinates,
        ),
      ).toEqual([
        [-66.158, -17.3899],
        [-66.168, -17.3901],
      ]);
      update.flush(routeResponse({ rowVersion: 32 }));
      await settle();

      findButton('Agregar punto de referencia').click();
      await settle();
      vi.spyOn(window, 'confirm').mockReturnValue(true);
      (fixture.componentInstance as unknown as { editor: () => { redraw: () => void } })
        .editor()
        .redraw();
      await settle();
      expect(drawing().mode).toBe('line');
      expect(adapter.mapClickHandlers.size).toBe(0);
      adapter.clickMap([-66.163, -17.3902]);
      await settle();
      expect(rows()).toHaveLength(2);
    });

    it('deshabilita Publicar con cambios sin guardar y lo explica', async () => {
      await renderRoute();
      expect(findButton('Publicar').disabled).toBe(false);
      expect(bodyText()).not.toContain('Guarde los cambios antes de publicar');
      drawing().emitChange(line(NEW_LINE));
      await settle();
      const publish = findButton('Publicar');
      expect(publish.disabled).toBe(true);
      expect(publish.getAttribute('aria-describedby')).toBe('publicar-recorrido-ayuda');
      expect(document.getElementById('publicar-recorrido-ayuda')?.textContent?.trim()).toBe(
        'Guarde los cambios antes de publicar',
      );
    });

    it('redibuja con confirmación y descarta los cambios', async () => {
      await renderRoute();
      const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
      findButton('Redibujar').click();
      await settle();
      expect(confirm).toHaveBeenCalledWith(REDRAW_ROUTE_MESSAGE);
      expect(drawing().loads).toHaveLength(1);

      confirm.mockReturnValue(true);
      findButton('Redibujar').click();
      await settle();
      expect(drawing().loads.at(-1)).toEqual([]);
      expect(drawing().mode).toBe('line');
      expect(fixture.nativeElement.querySelector('[data-testid="route-measure"]')).toBeNull();
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);

      findButton('Descartar cambios').click();
      await settle();
      expect(confirm).toHaveBeenLastCalledWith(DISCARD_ROUTE_MESSAGE);
      expect(drawing().loads.at(-1)).toEqual([line(ROUTE_LINE)]);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    });

    it('invierte el recorrido y avisa si el mapa no acepta la línea', async () => {
      await renderRoute();
      drawing().loadResult = false;
      findButton('Invertir').click();
      await settle();
      expect(drawing().loads.at(-1)).toEqual([line([...ROUTE_LINE].reverse())]);
      expect(landmarkNames()).toEqual(['La Cancha', 'Plaza Colón']);
      expect(bodyText()).toContain(ROUTE_LOAD_FAILED_MESSAGE);
    });

    it('elimina el borrador con su rowVersion y el 409 ofrece volver a cargar', async () => {
      await renderRoute();
      findButton('Eliminar borrador').click();
      await settle();
      expect(dialogElement()!.textContent).toContain('¿Eliminar el borrador (versión 2)?');
      findButton('Eliminar borrador', dialogElement()!).click();
      await settle();
      http.expectOne((req) => req.method === 'DELETE').flush(CONFLICT, CONFLICT_STATUS);
      await settle();
      expect(dialogElement()!.textContent).toContain(CONFLICT.detail);
      findButton('Volver a cargar', dialogElement()!).click();
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-2`)
        .flush(routeResponse({ rowVersion: 60 }));
      await settle();
      expect(dialogElement()).toBeNull();

      findButton('Eliminar borrador').click();
      await settle();
      findButton('Eliminar borrador', dialogElement()!).click();
      await settle();
      const remove = http.expectOne(
        (req) => req.url === `${TEST_API}/admin/routes/ruta-ida-2` && req.method === 'DELETE',
      );
      expect(remove.request.params.get('rowVersion')).toBe('60');
      remove.flush(null, { status: 204, statusText: 'No Content' });
      await settle();
      await settle();
      expect(navigate).toHaveBeenCalledWith(['/rutas/recorridos']);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    });

    it('importa el recorrido de una vuelta y lo deja pendiente de guardar', async () => {
      await renderRoute();
      findButton('Importar desde una vuelta').click();
      await settle();
      http
        .expectOne((req) => req.url === `${TEST_API}/admin/shifts`)
        .flush(page([shiftSummary()], 1, 1, 20));
      await settle();
      findButton('Elegir', dialogElement()!.querySelector('[data-testid="shifts"]')!).click();
      await settle();
      http.expectOne(`${TEST_API}/admin/shifts/turno-1`).flush(shiftDetailResponse());
      await settle();
      findButton('Elegir', dialogElement()!.querySelector('[data-testid="trips"]')!).click();
      await settle();
      http
        .expectOne((req) => req.url === `${TEST_API}/admin/shifts/turno-1/track`)
        .flush(shiftTrack({ tripId: 'vuelta-1', geometry: line(NEW_LINE) }));
      await settle(6);
      findButton('Reemplazar el recorrido', dialogElement()!).click();
      await settle(6);
      expect(dialogElement()).toBeNull();
      expect(drawing().loads.at(-1)).toEqual([line(NEW_LINE)]);
      expect(bodyText()).toContain('Se importó la vuelta 1 del bus 12');
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    });

    it('si al eliminar el borrador ya no existe, al cerrar avisa con Volver a cargar', async () => {
      await renderRoute();
      findButton('Eliminar borrador').click();
      await settle();
      findButton('Eliminar borrador', dialogElement()!).click();
      await settle();
      http
        .expectOne((req) => req.method === 'DELETE')
        .flush(
          { type: 'conflict', detail: 'Solo se puede modificar o eliminar una ruta en borrador.' },
          { status: 409, statusText: 'Conflict' },
        );
      await settle();
      expect(dialogElement()!.textContent).toContain('Solo se puede modificar');
      findButton('Cancelar', dialogElement()!).click();
      await settle();
      expect(dialogElement()).toBeNull();
      findButton('Volver a cargar').click();
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-2`)
        .flush(routeResponse({ status: 'Published', publishedAt: '2026-12-17T15:00:00Z' }));
      await settle(6);
      expect(queryButton('Guardar borrador')).toBeNull();
    });

    it('si al publicar ya no es borrador, el editor ofrece volver a cargar', async () => {
      await renderRoute();
      findButton('Publicar').click();
      await settle();
      findButton('Publicar', dialogElement()!).click();
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-2/publish`)
        .flush(
          { type: 'conflict', detail: 'Esta ruta ya fue publicada o archivada.' },
          { status: 409, statusText: 'Conflict' },
        );
      await settle();
      expect(dialogElement()).toBeNull();
      expect(bodyText()).toContain('Esta ruta ya fue publicada o archivada.');
      findButton('Volver a cargar').click();
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-2`)
        .flush(routeResponse({ status: 'Published', publishedAt: '2026-12-17T15:00:00Z' }));
      await settle(6);
      expect(queryButton('Guardar borrador')).toBeNull();
    });

    it('si la ventana se achica deshabilita también Eliminar borrador', async () => {
      await renderRoute();
      await resizeScreen(false);
      expect(findButton('Eliminar borrador').disabled).toBe(true);
    });

    it('avisa antes de salir o recargar con cambios sin guardar', async () => {
      await renderRoute();
      const quiet = new Event('beforeunload', { cancelable: true });
      window.dispatchEvent(quiet);
      expect(quiet.defaultPrevented).toBe(false);
      drawing().emitChange(line(NEW_LINE));
      await settle();
      const leaving = new Event('beforeunload', { cancelable: true });
      window.dispatchEvent(leaving);
      expect(leaving.defaultPrevented).toBe(true);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    });

    it('si la ventana se achica conserva los cambios y no deja guardar', async () => {
      await renderRoute();
      drawing().emitChange(line(NEW_LINE));
      await settle();
      await resizeScreen(false);
      expect(bodyText()).toContain(READ_ONLY_ROUTE_NOTICE);
      expect(drawing().mode).toBe('static');
      expect(findButton('Guardar borrador').disabled).toBe(true);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);

      await resizeScreen(true);
      expect(drawing().mode).toBe('select');
      expect(findButton('Guardar borrador').disabled).toBe(false);
    });

    it('publica y pasa a solo lectura con el aviso', async () => {
      await renderRoute();
      findButton('Publicar').click();
      await settle();
      expect(dialogElement()!.textContent).toContain('La versión 1 publicada pasa a archivada.');
      findButton('Publicar', dialogElement()!).click();
      await settle();
      const publish = http.expectOne(`${TEST_API}/admin/routes/ruta-ida-2/publish`);
      expect(publish.request.body).toEqual({ rowVersion: 31 });
      publish.flush({
        route: routeResponse({
          status: 'Published',
          publishedAt: '2026-12-17T15:00:00Z',
          publishedByName: 'Ana Rojas',
        }),
        warnings: [],
      });
      await settle(6);
      expect(bodyText()).toContain('Versión 2 publicada.');
      expect(bodyText()).toContain('Publicada el 17/12/2026 11:00 por Ana Rojas');
      expect(drawing().destroyed).toBe(true);
      expect(queryButton('Guardar borrador')).toBeNull();
      expect((adapter.sources.get('route') as { features: unknown[] }).features).toHaveLength(1);
      expect(
        (adapter.sources.get('route-reference') as { features: unknown[] }).features,
      ).toHaveLength(0);
    });

    it('si el borrador ya se publicó (409 conflict) vuelve a cargar en solo lectura', async () => {
      await renderRoute();
      drawing().emitChange(line(NEW_LINE));
      await settle();
      await save();
      expectUpdate().flush(
        { type: 'conflict', detail: 'Solo se puede modificar o eliminar una ruta en borrador.' },
        { status: 409, statusText: 'Conflict' },
      );
      await settle();
      expect(bodyText()).toContain('Solo se puede modificar o eliminar una ruta en borrador.');
      findButton('Volver a cargar').click();
      await settle();
      expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-2`)
        .flush(routeResponse({ status: 'Published', publishedAt: '2026-12-17T15:00:00Z' }));
      await settle(6);
      expect(queryButton('Guardar borrador')).toBeNull();
      expect(bodyText()).toContain('Publicada · versión 2 de la ida');
    });
  });

  describe('solo lectura', () => {
    it('muestra la publicada con sus puntos y crea una versión nueva', async () => {
      const published = routeResponse({
        id: 'ruta-ida-1',
        version: 1,
        status: 'Published',
        lengthM: 1593,
        publishedAt: '2026-12-01T15:00:00Z',
        publishedByName: 'Ana Rojas',
        warnings: [{ code: 'endpoints-apart', message: 'Los extremos están a 900 m.' }],
      });
      await renderRoute(published, {
        summaries: [PUBLISHED_OUT, INBOUND],
        routes: [INBOUND_ROUTE],
      });
      expect(adapter.drawing).toBeUndefined();
      expect(bodyText()).toContain('Publicada · versión 1 de la ida');
      expect(bodyText()).toContain('Publicada el 01/12/2026 11:00 por Ana Rojas');
      expect(bodyText()).toContain('Los extremos están a 900 m.');
      expect(
        fixture.nativeElement.querySelector('[data-testid="landmarks"]').textContent,
      ).toContain('1. Plaza Colón');
      expect((adapter.sources.get('route') as { features: unknown[] }).features).toHaveLength(1);

      findButton('Nueva versión').click();
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-1/draft`)
        .flush(routeResponse({ id: 'ruta-ida-3', version: 3 }));
      await settle();
      expect(navigate).toHaveBeenCalledWith(['/rutas/recorridos', 'ruta-ida-3']);
    });

    it('al pasar a la nueva versión edita sobre el mapa nuevo', async () => {
      freshMaps = true;
      const published = routeResponse({ id: 'ruta-ida-1', version: 1, status: 'Published' });
      await renderRoute(published, {
        summaries: [PUBLISHED_OUT, INBOUND],
        routes: [INBOUND_ROUTE],
      });
      const first = adapters[0];
      expect(first.drawing).toBeUndefined();

      fixture.componentRef.setInput('id', 'ruta-ida-3');
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-3`)
        .flush(routeResponse({ id: 'ruta-ida-3', version: 3 }));
      await settle();
      await flushContext(
        [routeSummary({ id: 'ruta-ida-3', version: 3 }), PUBLISHED_OUT, INBOUND],
        [INBOUND_ROUTE, published],
      );
      await finishLoadingMaps();

      expect(adapters).toHaveLength(2);
      expect(first.destroyed).toBe(true);
      expect(first.drawings).toHaveLength(0);
      const controller = adapters[1].drawing;
      expect(controller?.mode).toBe('select');
      expect(controller?.loads[0]).toEqual([line(ROUTE_LINE)]);
      expect(queryButton('Guardar borrador')).not.toBeNull();
      expect(queryButton('Redibujar')?.disabled).toBe(false);
    });

    it('en una pantalla chica muestra el borrador en solo lectura', async () => {
      await renderRoute(DRAFT, { wide: false });
      expect(adapter.drawing).toBeUndefined();
      expect(bodyText()).toContain('Para editar el recorrido use una computadora.');
      expect(bodyText()).toContain('Borrador · versión 2 de la ida');
    });

    it('al llegar desde el recorrido nuevo muestra el aviso de borrador creado', async () => {
      setScreen(true);
      adapter = new FakeMapAdapter();
      TestBed.configureTestingModule({
        providers: [
          ...providePanelTesting('TenantAdmin', LINE_105, adapter),
          provideRouter(
            [{ path: 'rutas', children: routesZonesRoutes }],
            withComponentInputBinding(),
          ),
        ],
      });
      http = TestBed.inject(HttpTestingController);
      await RouterTestingHarness.create();
      await TestBed.inject(Router).navigate(['/rutas/recorridos', 'ruta-ida-2'], {
        state: { notice: CREATED_ROUTE_NOTICE },
      });
      await settle();
      http.expectOne(`${TEST_API}/admin/routes/ruta-ida-2`).flush(DRAFT);
      await settle();
      await flushContext([routeSummary()]);
      expect(bodyText()).toContain(CREATED_ROUTE_NOTICE);
      expect(drawing().loads[0]).toEqual([line(ROUTE_LINE)]);
    });

    it('muestra un aviso si la ruta no existe', async () => {
      configure(true);
      fixture = TestBed.createComponent(RoutePage);
      fixture.componentRef.setInput('id', 'ruta-x');
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-x`)
        .flush({ title: 'No encontrado' }, { status: 404, statusText: 'Not Found' });
      await settle();
      expect(bodyText()).toContain('No encontramos esta ruta');
    });
  });

  describe('recorrido nuevo', () => {
    it('dibuja, crea con POST y reemplaza la URL por la del borrador', async () => {
      await renderNew();
      expect(bodyText()).toContain('Nuevo recorrido de la ida');
      expect(queryButton('Empezar desde la vuelta invertida')).not.toBeNull();
      findButton('Dibujar en el mapa').click();
      await settle(6);
      const controller = drawing();
      expect(controller.mode).toBe('line');
      expect(controller.options.snapTargets).toBeUndefined();
      expect(queryButton('Publicar')).toBeNull();
      expect(queryButton('Importar desde una vuelta')).toBeNull();

      await save();
      expect(bodyText()).toContain('Dibuje el recorrido en el mapa o impórtelo.');

      controller.emitChange(line(NEW_LINE));
      await settle();
      expect(controller.mode).toBe('select');
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
      await save();
      expect(controller.mode).toBe('static');
      const create = http.expectOne(
        (req) => req.url === `${TEST_API}/admin/routes` && req.method === 'POST',
      );
      expect(create.request.body).toEqual({
        lineId: LINE_105.id,
        direction: 'Outbound',
        geometry: { type: 'LineString', coordinates: NEW_LINE },
        landmarks: [],
      });
      create.flush(routeResponse({ id: 'ruta-ida-5', geometry: line(NEW_LINE), landmarks: [] }));
      await settle();
      expect(navigate).toHaveBeenCalledWith(['/rutas/recorridos', 'ruta-ida-5'], {
        replaceUrl: true,
        state: { notice: CREATED_ROUTE_NOTICE },
      });
      expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    });

    it('tras crear edita el borrador sobre el mapa nuevo', async () => {
      freshMaps = true;
      await renderNew();
      findButton('Dibujar en el mapa').click();
      await settle(6);
      const first = adapters[0];
      drawing().emitChange(line(NEW_LINE));
      await settle();
      await save();
      http
        .expectOne((req) => req.url === `${TEST_API}/admin/routes` && req.method === 'POST')
        .flush(routeResponse({ id: 'ruta-ida-5', geometry: line(NEW_LINE), landmarks: [] }));
      await settle();

      fixture.componentRef.setInput('linea', undefined);
      fixture.componentRef.setInput('sentido', undefined);
      fixture.componentRef.setInput('id', 'ruta-ida-5');
      await settle();
      http
        .expectOne(`${TEST_API}/admin/routes/ruta-ida-5`)
        .flush(routeResponse({ id: 'ruta-ida-5', geometry: line(NEW_LINE), landmarks: [] }));
      await settle();
      await flushContext([routeSummary({ id: 'ruta-ida-5' }), INBOUND], [INBOUND_ROUTE]);
      await finishLoadingMaps();

      expect(adapters).toHaveLength(2);
      expect(first.destroyed).toBe(true);
      expect(first.drawings).toHaveLength(1);
      const controller = adapters[1].drawing;
      expect(controller?.mode).toBe('select');
      expect(controller?.loads[0]).toEqual([line(NEW_LINE)]);
      expect(queryButton('Guardar borrador')).not.toBeNull();
    });

    it('empieza desde la vuelta invertida con sus puntos', async () => {
      await renderNew();
      findButton('Empezar desde la vuelta invertida').click();
      await settle(6);
      expect(drawing().loads[0]).toEqual([line([...INBOUND_LINE].reverse())]);
      expect(landmarkNames()).toEqual(['Plaza Colón', 'Terminal']);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
      await save();
      const create = http.expectOne((req) => req.method === 'POST');
      expect(create.request.body.landmarks.map((item: { name: string }) => item.name)).toEqual([
        'Plaza Colón',
        'Terminal',
      ]);
      create.flush(routeResponse({ id: 'ruta-ida-5' }));
      await settle();
    });

    it('importa un GPX eligiendo uno de sus recorridos', async () => {
      await renderNew([]);
      expect(queryButton('Empezar desde la vuelta invertida')).toBeNull();
      const points = (positions: LngLat[]) =>
        positions
          .map(([lng, lat]) => `<trkpt lat="${lat}" lon="${lng}"><ele>2560</ele></trkpt>`)
          .join('');
      await chooseFile(
        'grabado.gpx',
        `<?xml version="1.0"?><gpx version="1.1" xmlns="http://www.topografix.com/GPX/1/1">
          <trk><name>Mañana</name><trkseg>${points(ROUTE_LINE)}</trkseg></trk>
          <trk><name>Tarde</name><trkseg>${points(NEW_LINE)}</trkseg></trk></gpx>`,
      );
      expect(bodyText()).toContain('El archivo tiene 2 recorridos: elija uno');
      findButton('Usar', fixture.nativeElement.querySelectorAll('fieldset li')[1]).click();
      await settle(6);
      expect(drawing().loads[0]).toEqual([line(NEW_LINE)]);
      expect(drawing().mode).toBe('select');
      expect(adapter.fitted.at(-1)).toEqual([
        [-66.17, -17.395],
        [-66.16, -17.395],
      ]);
      expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    });

    it('ante el 409 de un borrador existente lleva a ese borrador', async () => {
      await renderNew();
      findButton('Empezar desde la vuelta invertida').click();
      await settle(6);
      await save();
      http
        .expectOne((req) => req.method === 'POST')
        .flush(
          { type: 'conflict', detail: 'Ya existe un borrador de la ida de esta línea.' },
          { status: 409, statusText: 'Conflict' },
        );
      await settle();
      expect(bodyText()).toContain('Ya existe un borrador de la ida de esta línea.');
      findButton('Abrir el borrador existente').click();
      await settle();
      http
        .expectOne(
          (req) =>
            req.url === `${TEST_API}/admin/routes` &&
            req.params.get('direction') === 'Outbound' &&
            req.params.get('status') === 'Draft',
        )
        .flush(page([routeSummary({ id: 'ruta-ida-7' })], 1, 1, 1));
      await settle();
      expect(navigate).toHaveBeenCalledWith(['/rutas/recorridos', 'ruta-ida-7']);
    });
  });
});

describe('routesZonesRoutes', () => {
  it('protege el recorrido nuevo y el borrador con el guard de cambios pendientes', () => {
    const children = routesZonesRoutes[0].children ?? [];
    for (const path of ['recorridos/nueva', 'recorridos/:id']) {
      expect(children.find((item) => item.path === path)?.canDeactivate).toEqual([
        pendingChangesGuard,
      ]);
    }
  });
});
