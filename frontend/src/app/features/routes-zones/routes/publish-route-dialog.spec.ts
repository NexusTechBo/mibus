import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PublishRouteResponse } from '../../../api/models/publish-route-response';
import { RouteResponse } from '../../../api/models/route-response';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import {
  dialogElement,
  findButton,
  pressEscape,
  providePanelTesting,
  routeResponse,
  settle,
  TEST_API,
} from '../../../testing/panel-testing';
import {
  PublishRouteData,
  PublishRouteDialog,
  RELOADED_ROUTE_NOTICE,
} from './publish-route-dialog';

const DRAFT = routeResponse({
  warnings: [
    {
      code: 'endpoints-apart',
      message: 'El inicio y el final de la ruta están a 900 m.',
    },
  ],
});

describe('PublishRouteDialog', () => {
  let http: HttpTestingController;
  let reload: ReturnType<typeof vi.fn<() => Promise<RouteResponse>>>;
  let onGone: ReturnType<typeof vi.fn<(message: string) => void>>;
  let result: Promise<PublishRouteResponse | undefined>;

  async function open(route: RouteResponse = DRAFT, previousVersion: number | null = 1) {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    reload = vi.fn<() => Promise<RouteResponse>>();
    onGone = vi.fn<(message: string) => void>();
    result = dialogResult(
      openPanelDialog<PublishRouteResponse, PublishRouteData, PublishRouteDialog>(
        TestBed.inject(Dialog),
        PublishRouteDialog,
        { route, previousVersion, reload, onGone },
      ),
    );
    await settle();
  }

  function expectPublish(): TestRequest {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/admin/routes/ruta-ida-2/publish` && req.method === 'POST',
    );
  }

  function text(): string {
    return dialogElement()?.textContent?.replace(/\s+/g, ' ') ?? '';
  }

  afterEach(() => http.verify());

  it('muestra las advertencias, la versión que se archiva y el efecto en pasajeros y buses', async () => {
    await open();
    expect(text()).toContain('Publicar la versión 2 de la ida');
    expect(text()).toContain('1,6 km · 2 puntos de referencia');
    expect(text()).toContain('El inicio y el final de la ruta están a 900 m.');
    expect(text()).toContain('La versión 1 publicada pasa a archivada.');
    expect(text()).toContain('en hasta 5 min');
    expect(text()).toContain('siguen con la versión anterior hasta que cambien de sentido');
    expect(text()).toContain('revise en Tarifas las advertencias de zonas');
  });

  it('sin versión anterior avisa que es el primer recorrido publicado', async () => {
    await open(routeResponse(), null);
    expect(text()).toContain('Es el primer recorrido publicado de la ida.');
  });

  it('se bloquea mientras publica y cierra con el resultado', async () => {
    await open();
    findButton('Publicar', dialogElement()!).click();
    await settle();
    const request = expectPublish();
    expect(request.request.body).toEqual({ rowVersion: 31 });
    expect(findButton('Publicando…', dialogElement()!).disabled).toBe(true);
    pressEscape();
    await settle();
    expect(dialogElement()).not.toBeNull();
    const published = {
      route: routeResponse({ status: 'Published', publishedAt: '2026-12-17T15:00:00Z' }),
      warnings: [],
    };
    request.flush(published);
    await settle();
    expect(await result).toEqual(published);
    expect(dialogElement()).toBeNull();
  });

  it('ante el 409 de una ruta que ya no es borrador cierra y avisa al editor', async () => {
    await open();
    findButton('Publicar', dialogElement()!).click();
    await settle();
    expectPublish().flush(
      { type: 'conflict', detail: 'Esta ruta ya fue publicada o archivada.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(onGone).toHaveBeenCalledWith('Esta ruta ya fue publicada o archivada.');
    expect(await result).toBeUndefined();
    expect(dialogElement()).toBeNull();
    expect(reload).not.toHaveBeenCalled();
  });

  it('ante el 409 de concurrencia recarga y publica con el rowVersion nuevo', async () => {
    await open();
    reload.mockResolvedValue(routeResponse({ rowVersion: 44 }));
    findButton('Publicar', dialogElement()!).click();
    await settle();
    expectPublish().flush(
      { type: 'concurrency-conflict', detail: 'Otro usuario modificó este registro.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(reload).toHaveBeenCalledTimes(1);
    expect(text()).toContain(RELOADED_ROUTE_NOTICE);
    expect(text()).not.toContain('900 m');
    findButton('Publicar', dialogElement()!).click();
    await settle();
    const retry = expectPublish();
    expect(retry.request.body).toEqual({ rowVersion: 44 });
    retry.flush({ route: routeResponse({ status: 'Published' }), warnings: [] });
    await settle();
    expect(dialogElement()).toBeNull();
  });
});
