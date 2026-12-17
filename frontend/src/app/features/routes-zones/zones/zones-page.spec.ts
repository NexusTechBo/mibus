import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ZoneResponse } from '../../../api/models/zone-response';
import { LngLat, PolygonShape } from '../../../shared/map/geojson';
import { FakeDrawController } from '../../../testing/fake-draw-controller';
import { FakeMapAdapter } from '../../../testing/fake-map-adapter';
import {
  bodyText,
  dialogElement,
  findButton,
  inputByLabel,
  LINE_105,
  page,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  typeInto,
} from '../../../testing/panel-testing';
import { ZonesPage } from './zones-page';

function square(lng: number, lat: number, size = 0.01): LngLat[] {
  return [
    [lng, lat],
    [lng + size, lat],
    [lng + size, lat + size],
    [lng, lat + size],
    [lng, lat],
  ];
}

function polygon(positions: LngLat[]): PolygonShape {
  return { type: 'Polygon', coordinates: [positions] };
}

function zone(
  overrides: Partial<ZoneResponse> & { id: string; name: string },
  positions?: LngLat[],
): ZoneResponse {
  return {
    areaM2: 1_174_000,
    status: 'Active',
    geometry: { type: 'Polygon', coordinates: [square(-66.16, -17.4)] },
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 5,
    ...overrides,
    ...(positions ? { geometry: { type: 'Polygon', coordinates: [positions] } } : {}),
  };
}

const CERCADO = zone({ id: 'zona-cercado', name: 'Cercado' });
const QUILLACOLLO = zone(
  { id: 'zona-quilla', name: 'Quillacollo', areaM2: 352_000 },
  square(-66.28, -17.4),
);
const VIEJA = zone({ id: 'zona-vieja', name: 'Vieja', status: 'Archived' }, square(-66.3, -17.5));

const NEW_BOUNDARY = square(-66.2, -17.45, 0.02);
const CONCURRENCY = {
  type: 'concurrency-conflict',
  detail: 'Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.',
};

interface ZoneFeature {
  geometry: PolygonShape;
  properties: { id: string; name: string; highlighted: boolean };
}

describe('ZonesPage', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<ZonesPage>;
  let adapter: FakeMapAdapter;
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

  async function render(zones: ZoneResponse[] = [CERCADO, QUILLACOLLO, VIEJA], wide = true) {
    setScreen(wide);
    adapter = new FakeMapAdapter();
    TestBed.configureTestingModule({
      providers: providePanelTesting('TenantAdmin', LINE_105, adapter),
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ZonesPage);
    await settle();
    expectList().flush(page(zones, zones.length, 1, 100));
    await settle(8);
  }

  function expectList(): TestRequest {
    const request = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/zones` && req.method === 'GET',
    );
    expect(request.request.params.get('pageSize')).toBe('100');
    expect(request.request.params.has('status')).toBe(false);
    return request;
  }

  function row(name: string): HTMLElement | null {
    return fixture.nativeElement.querySelector(`li[data-zone="${name}"]`);
  }

  function mapZones(): ZoneFeature[] {
    return (adapter.sources.get('zones') as { features: ZoneFeature[] }).features;
  }

  function drawing(): FakeDrawController {
    const controller = adapter.drawing;
    if (!controller) {
      throw new Error('No se empezó a dibujar');
    }
    return controller;
  }

  async function startEditing(name: string): Promise<void> {
    findButton('Editar', row(name)!).click();
    await settle(6);
  }

  async function save(): Promise<void> {
    findButton('Guardar zona').click();
    await settle();
  }

  function expectUpdate(id = CERCADO.id): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/admin/zones/${id}` && req.method === 'PUT',
    );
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
    http.verify();
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: originalMatchMedia,
    });
  });

  it('lista las zonas activas con su área, filtra las archivadas y dibuja las activas', async () => {
    await render();
    expect(bodyText()).toContain('2 activas · 1 archivada');
    expect(row('Cercado')?.textContent).toContain('Activa');
    expect(row('Cercado')?.textContent).toContain('1,17 km²');
    expect(row('Quillacollo')?.textContent).toContain('35,2 ha');
    expect(row('Vieja')).toBeNull();
    expect(mapZones().map((feature) => feature.properties.name)).toEqual([
      'Cercado',
      'Quillacollo',
    ]);
    expect(adapter.layers).toEqual([
      'zones-fill',
      'zones-outline',
      'zone-archived',
      'zone-review',
      'zones-label',
    ]);
    expect(adapter.fitted).toHaveLength(1);

    findButton('Archivadas').click();
    await settle();
    expect(row('Cercado')).toBeNull();
    expect(row('Vieja')?.textContent).toContain('Archivada');
    expect(queryButton('Editar', row('Vieja')!)).toBeNull();
    expect(mapZones()).toHaveLength(2);
  });

  it('guía con un estado vacío cuando no hay zonas', async () => {
    await render([]);
    expect(bodyText()).toContain('Aún no hay zonas tarifarias');
    expect(queryButton('Dibujar la primera zona')).not.toBeNull();
    findButton('Archivadas').click();
    await settle();
    expect(bodyText()).toContain('No hay zonas archivadas');
  });

  it('crea una zona dibujada con snapping hacia las demás y avisa del efecto inmediato', async () => {
    await render();
    findButton('Nueva zona').click();
    await settle(6);
    const controller = drawing();
    expect(controller.mode).toBe('polygon');
    expect(controller.options.snapTargets).toEqual([
      polygon(square(-66.16, -17.4)),
      polygon(square(-66.28, -17.4)),
    ]);
    expect(bodyText()).toContain('Haga clic en el mapa para marcar cada vértice');

    typeInto(inputByLabel('Nombre'), 'Tiquipaya');
    controller.emitChange(polygon(NEW_BOUNDARY));
    await settle();
    expect(controller.mode).toBe('select');
    expect(
      fixture.nativeElement.querySelector('[data-testid="zone-measure"]').textContent,
    ).toContain('· 4 vértices');

    await save();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/zones` && req.method === 'POST',
    );
    expect(create.request.body).toEqual({
      name: 'Tiquipaya',
      geometry: { type: 'Polygon', coordinates: [NEW_BOUNDARY] },
    });
    const created = zone({ id: 'zona-tiqui', name: 'Tiquipaya' }, NEW_BOUNDARY);
    create.flush(created);
    await settle();
    expectList().flush(page([CERCADO, QUILLACOLLO, created], 3, 1, 100));
    await settle();
    expect(bodyText()).toContain('Zona «Tiquipaya» creada.');
    expect(bodyText()).toContain('puede tardar hasta 1 min');
    expect(controller.destroyed).toBe(true);
    expect(row('Tiquipaya')).not.toBeNull();
  });

  it('pide el límite antes de guardar una zona nueva', async () => {
    await render();
    findButton('Nueva zona').click();
    await settle(6);
    typeInto(inputByLabel('Nombre'), 'Sacaba');
    await save();
    expect(
      fixture.nativeElement.querySelector('[data-testid="boundary-errors"]').textContent,
    ).toContain('Dibuje el límite de la zona en el mapa o impórtelo.');
  });

  it('crea una zona importada eligiendo uno de los polígonos del archivo', async () => {
    await render();
    findButton('Nueva zona').click();
    await settle(6);
    const second = square(-66.125, -17.25, 0.0625);
    const coordinates = (positions: LngLat[]) =>
      positions.map(([lng, lat]) => `${lng},${lat},0`).join(' ');
    await chooseFile(
      'zonas.kml',
      `<?xml version="1.0"?><kml xmlns="http://www.opengis.net/kml/2.2"><Document>
        <Placemark><name>Sacaba</name><MultiGeometry>
          <Polygon><outerBoundaryIs><LinearRing><coordinates>${coordinates(NEW_BOUNDARY)}</coordinates></LinearRing></outerBoundaryIs></Polygon>
          <Polygon><outerBoundaryIs><LinearRing><coordinates>${coordinates(second)}</coordinates></LinearRing></outerBoundaryIs></Polygon>
        </MultiGeometry></Placemark></Document></kml>`,
    );
    expect(bodyText()).toContain('El archivo tiene 2 polígonos: elija uno');
    findButton('Usar', fixture.nativeElement.querySelectorAll('fieldset li')[1]).click();
    await settle();

    const controller = drawing();
    expect(controller.loads.at(-1)).toEqual([polygon(second)]);
    expect(controller.mode).toBe('select');
    expect(adapter.fitted.at(-1)).toEqual([
      [-66.125, -17.25],
      [-66.0625, -17.1875],
    ]);

    typeInto(inputByLabel('Nombre'), 'Sacaba');
    await save();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/zones` && req.method === 'POST',
    );
    expect(create.request.body.geometry).toEqual({ type: 'Polygon', coordinates: [second] });
    create.flush(zone({ id: 'zona-sacaba', name: 'Sacaba' }, second));
    await settle();
    expectList().flush(page([CERCADO, QUILLACOLLO], 2, 1, 100));
    await settle();
  });

  it('muestra el error de un archivo inválido en el límite', async () => {
    await render();
    findButton('Nueva zona').click();
    await settle(6);
    await chooseFile('zona.kml', '<kml><Placemark></kml>');
    expect(
      fixture.nativeElement.querySelector('[data-testid="boundary-errors"]').textContent,
    ).toContain('El archivo no es un KML válido.');
    expect(drawing().loads).toHaveLength(1);
  });

  it('edita la zona sobre su polígono y envía la version en el PUT', async () => {
    await render();
    await startEditing('Cercado');
    const controller = drawing();
    expect(controller.loads[0]).toEqual([polygon(square(-66.16, -17.4))]);
    expect(controller.mode).toBe('select');
    expect(controller.options.snapTargets).toEqual([polygon(square(-66.28, -17.4))]);
    expect(mapZones().map((feature) => feature.properties.name)).toEqual(['Quillacollo']);
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);

    typeInto(inputByLabel('Nombre'), 'Cercado Centro');
    controller.emitChange(polygon(NEW_BOUNDARY));
    await settle();
    expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    await save();
    const update = expectUpdate();
    expect(update.request.body).toEqual({
      name: 'Cercado Centro',
      geometry: { type: 'Polygon', coordinates: [NEW_BOUNDARY] },
      version: 5,
    });
    update.flush(zone({ ...CERCADO, name: 'Cercado Centro', version: 6 }, NEW_BOUNDARY));
    await settle();
    expectList().flush(page([CERCADO, QUILLACOLLO], 2, 1, 100));
    await settle();
    expect(bodyText()).toContain('Zona «Cercado Centro» guardada.');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
  });

  it('ante un 409 combina los cambios y dibuja punteado el límite del servidor si ambos lo cambiaron', async () => {
    await render();
    await startEditing('Cercado');
    const controller = drawing();
    typeInto(inputByLabel('Nombre'), 'Cercado Centro');
    controller.emitChange(polygon(NEW_BOUNDARY));
    await settle();
    await save();
    expectUpdate().flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    expect(bodyText()).toContain('Otro usuario modificó este registro');

    findButton('Volver a cargar').click();
    await settle();
    const serverBoundary = square(-66.17, -17.41, 0.015);
    http
      .expectOne(`${TEST_API}/admin/zones/${CERCADO.id}`)
      .flush(zone({ ...CERCADO, version: 7 }, serverBoundary));
    await settle(6);

    expect(bodyText()).toContain('Se conservaron los campos que usted cambió');
    expect(bodyText()).toContain('Otra persona también cambió el límite');
    const review = adapter.sources.get('zone-review') as {
      features: { geometry: { coordinates: LngLat[] } }[];
    };
    expect(review.features[0].geometry.coordinates).toEqual(serverBoundary);
    expect(inputByLabel('Nombre').value).toBe('Cercado Centro');
    expect(controller.loads).toHaveLength(1);

    await save();
    const retry = expectUpdate();
    expect(retry.request.body).toEqual({
      name: 'Cercado Centro',
      geometry: { type: 'Polygon', coordinates: [NEW_BOUNDARY] },
      version: 7,
    });
    retry.flush(zone({ ...CERCADO, name: 'Cercado Centro', version: 8 }, NEW_BOUNDARY));
    await settle();
    expectList().flush(page([CERCADO, QUILLACOLLO], 2, 1, 100));
    await settle();
    expect((adapter.sources.get('zone-review') as { features: unknown[] }).features).toHaveLength(
      0,
    );
  });

  it('ante un 409 toma el límite del servidor si el usuario solo cambió el nombre', async () => {
    await render();
    await startEditing('Cercado');
    const controller = drawing();
    typeInto(inputByLabel('Nombre'), 'Cercado Centro');
    await save();
    expectUpdate().flush(CONCURRENCY, { status: 409, statusText: 'Conflict' });
    await settle();
    findButton('Volver a cargar').click();
    await settle();
    const serverBoundary = square(-66.17, -17.41, 0.015);
    http
      .expectOne(`${TEST_API}/admin/zones/${CERCADO.id}`)
      .flush(zone({ ...CERCADO, version: 7 }, serverBoundary));
    await settle(6);
    expect(controller.loads.at(-1)).toEqual([polygon(serverBoundary)]);
    expect(bodyText()).not.toContain('Otra persona también cambió el límite');

    await save();
    const retry = expectUpdate();
    expect(retry.request.body.geometry.coordinates).toEqual([serverBoundary]);
    expect(retry.request.body.version).toBe(7);
    retry.flush(zone({ ...CERCADO, version: 8 }, serverBoundary));
    await settle();
    expectList().flush(page([CERCADO, QUILLACOLLO], 2, 1, 100));
    await settle();
  });

  it('muestra el 422 de solape en el límite y resalta la zona nombrada', async () => {
    await render();
    await startEditing('Cercado');
    drawing().emitChange(polygon(NEW_BOUNDARY));
    await settle();
    await save();
    const detail =
      'La zona se superpone con la zona «Quillacollo». Ajuste el límite para que no se crucen (se tolera hasta 1000 m² en el borde).';
    expectUpdate().flush(
      { type: 'business-rule', title: 'Datos no aceptados', detail },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await settle();
    expect(
      fixture.nativeElement.querySelector('[data-testid="boundary-errors"]').textContent,
    ).toContain(detail);
    expect(
      mapZones().find((feature) => feature.properties.name === 'Quillacollo')?.properties
        .highlighted,
    ).toBe(true);

    drawing().emitChange(polygon(square(-66.2, -17.45, 0.005)));
    await settle();
    expect(fixture.nativeElement.querySelector('[data-testid="boundary-errors"]')).toBeNull();
    expect(mapZones()[0].properties.highlighted).toBe(false);
  });

  it('marca en el mapa el vértice de un 400 y muestra su texto', async () => {
    await render();
    await startEditing('Cercado');
    drawing().emitChange(polygon(NEW_BOUNDARY));
    await settle();
    await save();
    expectUpdate().flush(
      {
        title: 'Datos inválidos',
        errors: {
          'geometry.coordinates[0][2]': ['El punto 3 de la zona está fuera del área de servicio.'],
          name: ['Ingrese el nombre de la zona.'],
        },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();
    expect(
      fixture.nativeElement.querySelector('[data-testid="boundary-errors"]').textContent,
    ).toContain('El punto 3 de la zona está fuera del área de servicio.');
    expect(drawing().highlighted).toEqual(NEW_BOUNDARY[2]);
    expect(bodyText()).toContain('Ingrese el nombre de la zona.');
    expect(bodyText().match(/El punto 3 de la zona/g)).toHaveLength(1);
  });

  it('archiva con confirmación y muestra el 409 de uso en tarifas en la misma confirmación', async () => {
    await render();
    findButton('Archivar', row('Cercado')!).click();
    await settle();
    expect(dialogElement()?.textContent).toContain('¿Archivar la zona «Cercado»?');
    findButton('Archivar', dialogElement()!).click();
    await settle();
    const detail =
      'La zona se usa en el borrador de tarifas de la línea 105. Quite sus tramos antes de archivarla.';
    http
      .expectOne(`${TEST_API}/admin/zones/${CERCADO.id}/archive`)
      .flush(
        { type: 'conflict', title: 'No se puede completar la operación', detail },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    expect(dialogElement()?.textContent).toContain(detail);
    expect(queryButton('Volver a cargar', dialogElement()!)).toBeNull();

    findButton('Archivar', dialogElement()!).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/zones/${CERCADO.id}/archive`)
      .flush({ ...CERCADO, status: 'Archived' });
    await settle();
    expect(dialogElement()).toBeNull();
    expectList().flush(page([{ ...CERCADO, status: 'Archived' }, QUILLACOLLO], 2, 1, 100));
    await settle();
    expect(bodyText()).toContain('Zona «Cercado» archivada.');
    expect(row('Cercado')).toBeNull();
  });

  it('protege los cambios sin guardar al salir, recargar o cancelar', async () => {
    await render();
    findButton('Nueva zona').click();
    await settle(6);
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    const quiet = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(quiet);
    expect(quiet.defaultPrevented).toBe(false);

    typeInto(inputByLabel('Nombre'), 'Sacaba');
    await settle();
    expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    const leaving = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(leaving);
    expect(leaving.defaultPrevented).toBe(true);

    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    findButton('Cancelar').click();
    await settle();
    expect(confirm).toHaveBeenCalledTimes(1);
    expect(queryButton('Guardar zona')).not.toBeNull();

    confirm.mockReturnValue(true);
    findButton('Cancelar').click();
    await settle();
    expect(queryButton('Guardar zona')).toBeNull();
    expect(drawing().destroyed).toBe(true);
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
    confirm.mockRestore();
  });

  it('en una pantalla chica muestra las zonas en solo lectura', async () => {
    await render([CERCADO, QUILLACOLLO], false);
    expect(bodyText()).toContain('Para editar las zonas use una computadora.');
    expect(row('Cercado')).not.toBeNull();
    expect(queryButton('Nueva zona')).toBeNull();
    expect(queryButton('Editar', row('Cercado')!)).toBeNull();
    expect(queryButton('Archivar', row('Cercado')!)).toBeNull();
    expect(mapZones()).toHaveLength(2);
  });

  it('resalta por zoneId la zona del 422 de solape', async () => {
    await render();
    await startEditing('Cercado');
    drawing().emitChange(polygon(NEW_BOUNDARY));
    await settle();
    await save();
    expectUpdate().flush(
      {
        type: 'business-rule',
        title: 'Datos no aceptados',
        detail: 'La zona se superpone con otra zona.',
        zoneId: QUILLACOLLO.id,
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await settle();
    expect(
      mapZones().find((feature) => feature.properties.id === QUILLACOLLO.id)?.properties
        .highlighted,
    ).toBe(true);
  });

  it('sin zoneId resalta por el nombre aunque contenga «»', async () => {
    const norte = zone({ id: 'zona-norte', name: 'Zona «Norte»' }, square(-66.4, -17.4));
    const norteSur = zone({ id: 'zona-norte-sur', name: 'Norte» Sur' }, square(-66.5, -17.4));
    await render([CERCADO, norte, norteSur]);
    await startEditing('Cercado');
    drawing().emitChange(polygon(NEW_BOUNDARY));
    await settle();
    await save();
    expectUpdate().flush(
      {
        type: 'business-rule',
        detail:
          'La zona se superpone con la zona «Zona «Norte»». Ajuste el límite para que no se crucen.',
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await settle();
    const highlighted = mapZones()
      .filter((feature) => feature.properties.highlighted)
      .map((feature) => feature.properties.id);
    expect(highlighted).toEqual(['zona-norte']);
  });

  it('si la ventana se achica con el editor abierto, no deja guardar y conserva los cambios', async () => {
    await render();
    await startEditing('Cercado');
    const controller = drawing();
    typeInto(inputByLabel('Nombre'), 'Cercado Centro');
    controller.emitChange(polygon(NEW_BOUNDARY));
    await settle();

    await resizeScreen(false);
    expect(bodyText()).toContain('Sus cambios se conservan');
    expect(findButton('Guardar zona').disabled).toBe(true);
    expect(inputByLabel('Nombre').closest('fieldset')?.disabled).toBe(true);
    expect(findButton('Importar KML o GeoJSON').closest('fieldset')?.disabled).toBe(true);
    expect(controller.mode).toBe('static');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    fixture.nativeElement
      .querySelector('form')
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    await resizeScreen(true);
    expect(bodyText()).not.toContain('Sus cambios se conservan');
    expect(controller.mode).toBe('select');
    expect(inputByLabel('Nombre').value).toBe('Cercado Centro');
    await save();
    const update = expectUpdate();
    expect(update.request.body.name).toBe('Cercado Centro');
    expect(update.request.body.geometry.coordinates).toEqual([NEW_BOUNDARY]);
    update.flush(zone({ ...CERCADO, name: 'Cercado Centro', version: 6 }, NEW_BOUNDARY));
    await settle();
    expectList().flush(page([CERCADO, QUILLACOLLO], 2, 1, 100));
    await settle();
  });

  it('dibuja punteada la zona archivada elegida y sigue el filtro al tocar una activa en el mapa', async () => {
    await render();
    findButton('Archivadas').click();
    await settle();
    findButton('Vieja', row('Vieja')!).click();
    await settle();
    const archived = adapter.sources.get('zone-archived') as {
      features: { geometry: { coordinates: LngLat[] } }[];
    };
    expect(archived.features[0].geometry.coordinates).toEqual(square(-66.3, -17.5));
    const vieja = square(-66.3, -17.5);
    expect(adapter.fitted.at(-1)).toEqual([vieja[0], vieja[2]]);

    adapter.click('zones-fill', { id: CERCADO.id });
    await settle();
    expect(findButton('Activas').getAttribute('aria-pressed')).toBe('true');
    expect(row('Cercado')?.classList).toContain('bg-primary-soft');
    expect((adapter.sources.get('zone-archived') as { features: unknown[] }).features).toHaveLength(
      0,
    );
  });

  it('importa y guarda aunque no cargue el dibujo, y avisa', async () => {
    await render();
    vi.spyOn(adapter, 'startDrawing').mockRejectedValue(new Error('chunk'));
    findButton('Nueva zona').click();
    await settle(6);
    expect(bodyText()).toContain('No se pudo cargar el editor del mapa');
    expect(findButton('Importar KML o GeoJSON').disabled).toBe(false);
    await chooseFile(
      'zona.geojson',
      JSON.stringify({ type: 'Polygon', coordinates: [NEW_BOUNDARY] }),
    );
    expect(bodyText()).toContain('El dibujo en el mapa no está disponible');
    typeInto(inputByLabel('Nombre'), 'Sacaba');
    await save();
    const create = http.expectOne(
      (req) => req.url === `${TEST_API}/admin/zones` && req.method === 'POST',
    );
    expect(create.request.body.geometry.coordinates).toEqual([NEW_BOUNDARY]);
    create.flush(zone({ id: 'zona-sacaba', name: 'Sacaba' }, NEW_BOUNDARY));
    await settle();
    expectList().flush(page([CERCADO, QUILLACOLLO], 2, 1, 100));
    await settle();
  });

  it('avisa si el mapa no acepta el límite importado', async () => {
    await render();
    findButton('Nueva zona').click();
    await settle(6);
    drawing().loadResult = false;
    await chooseFile(
      'zona.geojson',
      JSON.stringify({ type: 'Polygon', coordinates: [NEW_BOUNDARY] }),
    );
    expect(bodyText()).toContain('No se pudo mostrar el límite en el mapa para editarlo');
    drawing().emitChange(polygon(NEW_BOUNDARY));
    await settle();
    expect(bodyText()).not.toContain('No se pudo mostrar el límite en el mapa');
  });
});
