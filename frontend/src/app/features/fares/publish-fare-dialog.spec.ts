import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FareTableResponse } from '../../api/models/fare-table-response';
import { PublishFareTableResponse } from '../../api/models/publish-fare-table-response';
import { dialogResult, openPanelDialog } from '../../shared/ui/dialog';
import {
  dialogElement,
  fareRule,
  fareSummary,
  fareTable,
  findButton,
  LINE_105,
  page,
  pressEscape,
  providePanelTesting,
  settle,
  TEST_API,
  ZONE_CBBA,
  ZONE_QUILLA,
} from '../../testing/panel-testing';
import { PublishFareData, PublishFareDialog, RELOADED_DRAFT_NOTICE } from './publish-fare-dialog';

const CURRENT_SUMMARY = fareSummary({
  id: 'tarifa-2',
  version: 2,
  status: 'Published',
  state: 'Current',
  effectiveFrom: '2026-11-01T04:00:00Z',
});
const CURRENT = fareTable({
  id: 'tarifa-2',
  version: 2,
  status: 'Published',
  state: 'Current',
  effectiveFrom: '2026-11-01T04:00:00Z',
  rules: [
    fareRule(ZONE_CBBA, ZONE_CBBA, 'General', 250),
    fareRule(ZONE_CBBA, ZONE_QUILLA, 'General', 400),
    fareRule(ZONE_QUILLA, ZONE_QUILLA, 'General', 200),
    fareRule({ id: 'zona-tiquipaya', name: 'Tiquipaya' }, ZONE_QUILLA, 'General', 450),
  ],
});
const DRAFT = fareTable({
  effectiveFrom: '2026-12-20T04:00:00Z',
  warnings: [
    {
      code: 'zone-off-route',
      message: 'Ninguna ruta publicada cruza la zona Quillacollo.',
    },
  ],
});

describe('PublishFareDialog', () => {
  let http: HttpTestingController;
  let reload: ReturnType<typeof vi.fn<() => Promise<FareTableResponse>>>;
  let result: Promise<PublishFareTableResponse | undefined>;

  async function open(table: FareTableResponse = DRAFT) {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    reload = vi.fn<() => Promise<FareTableResponse>>();
    result = dialogResult(
      openPanelDialog<PublishFareTableResponse, PublishFareData, PublishFareDialog>(
        TestBed.inject(Dialog),
        PublishFareDialog,
        { table, reload },
      ),
    );
    await settle();
  }

  function expectList(): TestRequest {
    return http.expectOne(
      (req) =>
        req.url === `${TEST_API}/admin/fares` &&
        req.params.get('lineId') === LINE_105.id &&
        req.params.get('pageSize') === '100',
    );
  }

  async function loadComparison() {
    expectList().flush(page([fareSummary(), CURRENT_SUMMARY], 2, 1, 100));
    await settle();
    http.expectOne(`${TEST_API}/admin/fares/tarifa-2`).flush(CURRENT);
    await settle();
  }

  function expectPublish(): TestRequest {
    return http.expectOne(`${TEST_API}/admin/fares/tarifa-3/publish`);
  }

  function text(): string {
    return dialogElement()?.textContent?.replace(/\s+/g, ' ') ?? '';
  }

  afterEach(() => http.verify());

  it('muestra la vigencia, las advertencias y los cambios de la General frente a la vigente', async () => {
    await open();
    expect(text()).toContain('Publicar la versión 3');
    expect(text()).toContain('Rige desde el 20/12/2026 00:00 (hora de La Paz).');
    expect(text()).toContain('Ninguna ruta publicada cruza la zona Quillacollo.');
    expect(text()).toContain('Comparando con la tarifa vigente…');
    await loadComparison();
    const changes = [...dialogElement()!.querySelectorAll('section li')].map((item) =>
      item.textContent?.trim(),
    );
    expect(changes).toEqual([
      'Dentro de Cochabamba: Bs 2,50 → Bs 3,00',
      'Dentro de Quillacollo: Bs 2,00 → Bs 2,90',
      'Quillacollo ↔ Tiquipaya: se quita (era Bs 4,50)',
    ]);
    expect(text()).toContain('Frente a la vigente (versión 2)');
    expect(text()).toContain('Lo publicado no se puede editar');
    expect(text()).toContain('en hasta 5 min');
  });

  it('sin tarifa vigente avisa que es la primera', async () => {
    await open(fareTable());
    expectList().flush(page([fareSummary()], 1, 1, 100));
    await settle();
    expect(text()).toContain('Rige en cuanto la publique.');
    expect(text()).toContain('Es la primera tarifa publicada de la línea.');
  });

  it('se bloquea mientras envía y cierra con el resultado', async () => {
    await open();
    await loadComparison();
    findButton('Publicar', dialogElement()!).click();
    await settle();
    const publish = expectPublish();
    expect(publish.request.body).toEqual({ rowVersion: 11 });
    expect(findButton('Publicando…', dialogElement()!).disabled).toBe(true);
    expect(findButton('Cancelar', dialogElement()!).disabled).toBe(true);
    pressEscape();
    await settle();
    expect(dialogElement()).not.toBeNull();
    const response = {
      fareTable: fareTable({ status: 'Published', state: 'Scheduled' }),
      warnings: [],
    };
    publish.flush(response);
    await settle();
    expect(dialogElement()).toBeNull();
    expect(await result).toEqual(response);
  });

  it('muestra el 422 dentro del diálogo', async () => {
    await open();
    await loadComparison();
    findButton('Publicar', dialogElement()!).click();
    await settle();
    expectPublish().flush(
      {
        type: 'business-rule',
        detail: 'El tramo dentro de «Sacaba» no tiene tarifa general. Es obligatoria.',
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    await settle();
    expect(text()).toContain('El tramo dentro de «Sacaba» no tiene tarifa general.');
    expect(findButton('Publicar', dialogElement()!).disabled).toBe(false);
    expect(reload).not.toHaveBeenCalled();
  });

  it('muestra el 409 de una programada existente', async () => {
    await open();
    expectList().flush(
      page(
        [
          fareSummary(),
          fareSummary({
            id: 'tarifa-4',
            version: 4,
            status: 'Published',
            state: 'Scheduled',
            effectiveFrom: '2026-12-24T04:00:00Z',
          }),
        ],
        2,
        1,
        100,
      ),
    );
    await settle();
    expect(text()).toContain('La versión 4 ya está programada desde el 24/12/2026 00:00');
    findButton('Publicar', dialogElement()!).click();
    await settle();
    expectPublish().flush(
      {
        type: 'conflict',
        detail:
          'La versión 4 ya está programada para regir desde el 24/12/2026 00:00. Archívela antes de publicar otra tarifa.',
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(text()).toContain('Archívela antes de publicar otra tarifa.');
    expect(reload).not.toHaveBeenCalled();
  });

  it('ante el 409 de concurrencia recarga el borrador y publica con el rowVersion nuevo', async () => {
    await open();
    await loadComparison();
    reload.mockResolvedValue(fareTable({ ...DRAFT, rowVersion: 30 }));
    findButton('Publicar', dialogElement()!).click();
    await settle();
    expectPublish().flush(
      { type: 'concurrency-conflict', detail: 'Otro usuario modificó este registro.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    await settle();
    expect(reload).toHaveBeenCalledTimes(1);
    expect(text()).toContain(RELOADED_DRAFT_NOTICE);
    findButton('Publicar', dialogElement()!).click();
    await settle();
    const retry = expectPublish();
    expect(retry.request.body).toEqual({ rowVersion: 30 });
    retry.flush({ fareTable: fareTable({ status: 'Published', state: 'Current' }), warnings: [] });
    await settle();
  });
});
