import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { UserRole } from '../../api/models/user-role';
import { AlertSummaryStore } from '../../core/alerts/alert-summary.store';
import {
  alertResponse,
  bodyText,
  dialogElement,
  findButton,
  inputByLabel,
  page,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { ActiveAlerts } from './active-alerts';
import { OPEN_ALERTS_POLL_MS } from './open-alerts-feed';

describe('ActiveAlerts', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<ActiveAlerts>;

  const expectList = () => http.expectOne((request) => request.url === `${TEST_API}/admin/alerts`);
  const root = () => fixture.nativeElement as HTMLElement;
  const text = () => root().textContent?.replace(/\s+/g, ' ') ?? '';

  async function render(role: UserRole = 'TenantAdmin') {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ActiveAlerts);
    await settle();
  }

  afterEach(() => {
    TestBed.inject(Dialog).closeAll();
    fixture.destroy();
    http.verify();
    vi.useRealTimers();
  });

  it('lista las abiertas de toda la central con su línea, chofer y atención', async () => {
    await render();
    const request = expectList();
    expect(request.request.params.get('status')).toBe('Open');
    expect(request.request.params.has('lineId')).toBe(false);
    request.flush(
      page([
        alertResponse(),
        alertResponse({
          id: 'alerta-2',
          type: 'NoSignal',
          busId: 'bus-12',
          internalNumber: '12',
          lineId: 'linea-210',
          lineCode: '210',
          acknowledgedAt: '2026-12-15T14:05:00Z',
          acknowledgedByName: 'Ana Rojas',
          note: 'Zona sin cobertura',
        }),
      ]),
    );
    await settle();

    expect(text()).toContain('2 alertas activas · 1 sin atender');
    expect(text()).toContain('Int. 27 fuera de ruta · línea 105');
    expect(text()).toContain('Int. 12 sin señal');
    expect(text()).toContain('Atendida por Ana Rojas el 15/12/2026 10:05');
    expect(text()).toContain('«Zona sin cobertura»');
    expect(root().querySelectorAll('[aria-label^="Atender la alerta"]')).toHaveLength(1);
    const map = root().querySelector<HTMLAnchorElement>(
      'a[aria-label="Ver en el mapa el Int. 27"]',
    )!;
    expect(map.getAttribute('href')).toBe('/monitoreo?linea=linea-105&bus=bus-27');
    const shift = root().querySelector<HTMLAnchorElement>(
      'a[aria-label="Ver el turno del Int. 27"]',
    )!;
    expect(shift.getAttribute('href')).toBe('/turnos/turno-27');

    const onlyPending = inputByLabel('Solo sin atender', root());
    onlyPending.checked = true;
    onlyPending.dispatchEvent(new Event('change'));
    await settle();
    expect(text()).not.toContain('Int. 12 sin señal');
  });

  it('filtra por línea en el servidor', async () => {
    await render();
    expectList().flush(page([]));
    await settle();
    expect(text()).toContain('Sin alertas activas');
    typeInto(inputByLabel('Línea', root()) as unknown as HTMLSelectElement, 'linea-210');
    await settle();
    const request = expectList();
    expect(request.request.params.get('lineId')).toBe('linea-210');
    request.flush(page([]));
  });

  it('se actualiza cada 15 s y con 304 conserva la lista', async () => {
    vi.useFakeTimers();
    await render();
    expectList().flush(page([alertResponse()]), { headers: { ETag: 'W/"a"' } });
    await settle();
    vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS);
    const again = expectList();
    expect(again.request.headers.get('If-None-Match')).toBe('W/"a"');
    again.flush(null, { status: 304, statusText: 'Not Modified' });
    await settle();
    expect(text()).toContain('Int. 27 fuera de ruta');
  });

  it('avisa si hay más abiertas de las que se muestran', async () => {
    await render();
    expectList().flush(page([alertResponse()], 130, 1, 100));
    await settle();
    expect(text()).toContain('Se muestran las 1 más recientes de 130.');
  });

  it('el operador atiende: guarda, avisa y refresca la lista y el contador', async () => {
    await render('TenantOperator');
    expectList().flush(page([alertResponse()]));
    await settle();
    const summary = vi.spyOn(TestBed.inject(AlertSummaryStore), 'refresh');

    root()
      .querySelector<HTMLButtonElement>('[aria-label="Atender la alerta del Int. 27"]')!
      .click();
    await settle();
    typeInto(inputByLabel('Nota (opcional)', dialogElement()!), 'Bloqueo en la avenida');
    await settle();
    findButton('Marcar como atendida', dialogElement()!).click();
    await settle();
    const acknowledge = http.expectOne(`${TEST_API}/admin/alerts/alerta-1/acknowledge`);
    expect(acknowledge.request.body).toEqual({ note: 'Bloqueo en la avenida' });
    acknowledge.flush(
      alertResponse({
        acknowledgedAt: '2026-12-15T14:05:00Z',
        acknowledgedByName: 'Operador Uno',
        note: 'Bloqueo en la avenida',
      }),
    );
    await settle();
    await settle();
    expectList().flush(page([alertResponse({ acknowledgedAt: '2026-12-15T14:05:00Z' })]));
    await settle();
    expect(bodyText()).toContain('Alerta del Int. 27 marcada como atendida.');
    expect(summary).toHaveBeenCalled();
    expect(queryButton('Atender', root())).toBeNull();
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Ver en el mapa el Int. 27');
  });

  it('si la alerta atendida deja de verse, el foco va al aviso', async () => {
    await render();
    expectList().flush(page([alertResponse()]));
    await settle();
    const onlyPending = inputByLabel('Solo sin atender', root());
    onlyPending.checked = true;
    onlyPending.dispatchEvent(new Event('change'));
    await settle();

    root()
      .querySelector<HTMLButtonElement>('[aria-label="Atender la alerta del Int. 27"]')!
      .click();
    await settle();
    findButton('Marcar como atendida', dialogElement()!).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/alerts/alerta-1/acknowledge`)
      .flush(alertResponse({ acknowledgedAt: '2026-12-15T14:05:00Z', acknowledgedByName: 'Ana' }));
    await settle();
    await settle();
    expectList().flush(page([alertResponse({ acknowledgedAt: '2026-12-15T14:05:00Z' })]));
    await settle();
    expect(document.activeElement?.textContent).toContain(
      'Alerta del Int. 27 marcada como atendida.',
    );
  });

  it('con un error de consulta conserva el resumen anterior', async () => {
    vi.useFakeTimers();
    await render();
    expectList().flush(page([alertResponse()]));
    await settle();
    const summary = () => root().querySelector('[aria-live="polite"]')?.textContent?.trim();
    expect(summary()).toBe('1 alerta activa · 1 sin atender');

    vi.advanceTimersByTime(OPEN_ALERTS_POLL_MS);
    expectList().flush(null, { status: 500, statusText: 'Error' });
    await settle();
    expect(text()).toContain('No se pudieron actualizar las alertas.');
    expect(summary()).toBe('1 alerta activa · 1 sin atender');
  });

  it('tras un 409 refresca la lista al cerrar el diálogo', async () => {
    await render();
    expectList().flush(page([alertResponse()]));
    await settle();
    root()
      .querySelector<HTMLButtonElement>('[aria-label="Atender la alerta del Int. 27"]')!
      .click();
    await settle();
    findButton('Marcar como atendida', dialogElement()!).click();
    await settle();
    http
      .expectOne(`${TEST_API}/admin/alerts/alerta-1/acknowledge`)
      .flush(
        { type: 'conflict', detail: 'Ya la atendió Ana Rojas.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    expect(dialogElement()!.textContent).toContain('Ya la atendió Ana Rojas.');
    findButton('Cancelar', dialogElement()!).click();
    await settle();
    await settle();
    expect(document.activeElement?.getAttribute('aria-label')).toBe(
      'Atender la alerta del Int. 27',
    );
    expectList().flush(
      page([
        alertResponse({ acknowledgedAt: '2026-12-15T14:05:00Z', acknowledgedByName: 'Ana Rojas' }),
      ]),
    );
    await settle();
    expect(text()).toContain('Atendida por Ana Rojas');
  });
});
