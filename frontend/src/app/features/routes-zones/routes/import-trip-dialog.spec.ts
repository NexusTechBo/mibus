import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import { FakeMapAdapter } from '../../../testing/fake-map-adapter';
import {
  dialogElement,
  findButton,
  inputByLabel,
  LINE_105,
  page,
  providePanelTesting,
  settle,
  shiftDetailResponse,
  shiftSummary,
  shiftTrack,
  TEST_API,
  tripResponse,
  typeInto,
} from '../../../testing/panel-testing';
import {
  ImportedTrip,
  ImportTripData,
  ImportTripDialog,
  NO_TRACK_MESSAGE,
} from './import-trip-dialog';

const TRACK = shiftTrack({
  tripId: 'vuelta-1',
  geometry: {
    type: 'LineString',
    coordinates: [
      [-66.17, -17.39],
      [-66.16, -17.39],
      [-66.15, -17.39],
    ],
  },
});

describe('ImportTripDialog', () => {
  let http: HttpTestingController;
  let adapter: FakeMapAdapter;
  let result: Promise<ImportedTrip | undefined>;

  async function open() {
    adapter = new FakeMapAdapter();
    TestBed.configureTestingModule({
      providers: providePanelTesting('TenantAdmin', LINE_105, adapter),
    });
    http = TestBed.inject(HttpTestingController);
    result = dialogResult(
      openPanelDialog<ImportedTrip, ImportTripData, ImportTripDialog>(
        TestBed.inject(Dialog),
        ImportTripDialog,
        { lineId: LINE_105.id, lineCode: '105', direction: 'Outbound' },
      ),
    );
    await settle();
  }

  function expectShifts(pageNumber: number): TestRequest {
    return http.expectOne(
      (req) =>
        req.url === `${TEST_API}/admin/shifts` &&
        req.params.get('lineId') === LINE_105.id &&
        req.params.get('page') === String(pageNumber) &&
        req.params.get('pageSize') === '20',
    );
  }

  function expectTrack(simplifyM: string): TestRequest {
    return http.expectOne(
      (req) =>
        req.url === `${TEST_API}/admin/shifts/turno-1/track` &&
        req.params.get('tripId') === 'vuelta-1' &&
        req.params.get('simplifyM') === simplifyM,
    );
  }

  function text(): string {
    return dialogElement()?.textContent?.replace(/\s+/g, ' ') ?? '';
  }

  async function chooseTrip(): Promise<void> {
    expectShifts(1).flush(page([shiftSummary()], 1, 1, 20));
    await settle();
    findButton('Elegir', dialogElement()!.querySelector('[data-testid="shifts"]')!).click();
    await settle();
    http.expectOne(`${TEST_API}/admin/shifts/turno-1`).flush(
      shiftDetailResponse({
        trips: [
          tripResponse(),
          tripResponse({ id: 'vuelta-2', sequence: 2, direction: 'Inbound' }),
          tripResponse({ id: 'vuelta-3', sequence: 3, endedAt: null }),
        ],
      }),
    );
    await settle();
  }

  afterEach(() => http.verify());

  it('pagina los turnos de la línea de a 20', async () => {
    await open();
    expectShifts(1).flush(page([shiftSummary()], 25, 1, 20));
    await settle();
    expect(text()).toContain('Bus 12');
    expect(text()).toContain('1–20 de 25');
    findButton('Siguiente', dialogElement()!).click();
    await settle();
    expectShifts(2).flush(page([shiftSummary({ id: 'turno-2' })], 25, 2, 20));
    await settle();
    expect(text()).toContain('21–25 de 25');
    findButton('Cancelar', dialogElement()!).click();
    await settle();
    expect(await result).toBeUndefined();
  });

  it('muestra solo las vueltas terminadas del sentido y recorta la vista previa', async () => {
    await open();
    await chooseTrip();
    const trips = dialogElement()!.querySelector('[data-testid="trips"]')!;
    expect(trips.textContent).toContain('Vuelta 1');
    expect(trips.textContent).not.toContain('Vuelta 2');
    expect(trips.textContent).not.toContain('Vuelta 3');
    findButton('Elegir', trips).click();
    await settle();

    expectTrack('10').flush(TRACK);
    await settle(6);
    expect(adapter.layers).toContain('import-preview-kept');
    expect(adapter.fitted).toHaveLength(1);
    const result1 = dialogElement()!.querySelector('[data-testid="trip-result"]')!.textContent!;
    expect(result1).toContain('2,1 km · 3 puntos');

    typeInto(inputByLabel('Simplificar', dialogElement()!) as never, '20');
    await settle();
    expectTrack('20').flush(TRACK);
    await settle(6);

    const trimStart = inputByLabel('Recortar el inicio', dialogElement()!);
    expect(trimStart.max).toBe('2120');
    typeInto(trimStart, '500');
    await settle();
    expect(text()).toContain('Recortar el inicio: 500 m');
    expect(text()).toContain('Recorrido resultante: 1,6 km');

    findButton('Reemplazar el recorrido', dialogElement()!).click();
    await settle();
    const imported = await result;
    expect(imported?.coordinates).toHaveLength(3);
    expect(imported?.coordinates[0][0]).toBeCloseTo(-66.1653, 3);
    expect(imported?.coordinates.at(-1)).toEqual([-66.15, -17.39]);
    expect(imported?.description).toContain('Se importó la vuelta 1 del bus 12');
  });

  it('avisa si la vuelta no tiene recorrido grabado y no deja reemplazar', async () => {
    await open();
    await chooseTrip();
    findButton('Elegir', dialogElement()!.querySelector('[data-testid="trips"]')!).click();
    await settle();
    expectTrack('10').flush(shiftTrack({ tripId: 'vuelta-1', geometry: null, pointCount: 1 }));
    await settle(6);
    expect(text()).toContain(NO_TRACK_MESSAGE);
    expect(findButton('Reemplazar el recorrido', dialogElement()!).disabled).toBe(true);

    findButton('Elegir otra vuelta', dialogElement()!).click();
    await settle();
    expect(dialogElement()!.querySelector('[data-testid="trips"]')).not.toBeNull();
    findButton('Elegir otro turno', dialogElement()!).click();
    await settle();
    expect(dialogElement()!.querySelector('[data-testid="shifts"]')).not.toBeNull();
  });
});
