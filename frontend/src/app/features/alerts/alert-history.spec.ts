import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController } from '@angular/common/http/testing';
import { WritableSignal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SessionStore } from '../../core/auth/session.store';
import {
  alertResponse,
  dialogElement,
  findButton,
  inputByLabel,
  page,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { AlertHistory } from './alert-history';

describe('AlertHistory', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<AlertHistory>;

  const expectList = () => http.expectOne((request) => request.url === `${TEST_API}/admin/alerts`);
  const root = () => fixture.nativeElement as HTMLElement;
  const text = () => root().textContent?.replace(/\s+/g, ' ') ?? '';
  const select = (label: string) => inputByLabel(label, root()) as unknown as HTMLSelectElement;

  const closed = alertResponse({
    id: 'alerta-9',
    type: 'Stopped',
    status: 'Closed',
    startedAt: '2026-12-14T12:00:00Z',
    closedAt: '2026-12-14T12:25:00Z',
    closeReason: 'ShiftEnded',
    landmarkName: 'Terminal Norte',
    peakOffRouteM: null,
  });

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting('TenantOperator') });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(AlertHistory);
    await settle();
  });

  afterEach(() => {
    TestBed.inject(Dialog).closeAll();
    http.verify();
  });

  it('muestra todas las alertas de la central con su cierre y atención', async () => {
    const request = expectList();
    expect(request.request.params.keys().sort()).toEqual(['page', 'pageSize']);
    expect(request.request.params.get('pageSize')).toBe('20');
    request.flush(
      page(
        [
          alertResponse({
            acknowledgedAt: '2026-12-15T14:05:00Z',
            acknowledgedByName: 'Ana Rojas',
            note: 'Desvío por bloqueo',
          }),
          closed,
        ],
        25,
      ),
    );
    await settle();

    expect(text()).toContain('Fuera de ruta');
    expect(text()).toContain('Int. 27');
    expect(text()).toContain('15/12/2026 09:54');
    expect(text()).toContain('Atendida por Ana Rojas el 15/12/2026 10:05');
    expect(text()).toContain('«Desvío por bloqueo»');
    expect(text()).toContain('Detenido');
    expect(text()).toContain('Cerca de Terminal Norte');
    expect(text()).toContain('25 min');
    expect(text()).toContain('Terminó el turno · 14/12/2026 08:25');
    expect(text()).toContain('1–20 de 25');
    expect(
      root().querySelector('a[aria-label="Ver en el mapa el Int. 27"]')?.getAttribute('href'),
    ).toBe('/monitoreo?linea=linea-105&bus=bus-27');
    expect(
      root().querySelector('a[aria-label="Ver el turno del Int. 27"]')?.getAttribute('href'),
    ).toBe('/turnos/turno-27');
  });

  it('filtra por línea, tipo, estado, atención y fechas de La Paz, volviendo a la página 1', async () => {
    expectList().flush(page([closed], 45));
    await settle();
    findButton('Siguiente', root()).click();
    await settle();
    expect(expectList().request.params.get('page')).toBe('2');

    typeInto(select('Línea'), 'linea-210');
    typeInto(select('Tipo'), 'Stopped');
    typeInto(select('Estado'), 'Closed');
    typeInto(select('Atención'), 'no');
    typeInto(inputByLabel('Desde', root()), '2026-12-01');
    typeInto(inputByLabel('Hasta', root()), '2026-12-15');
    await settle();
    const request = expectList();
    expect(request.request.params.get('page')).toBe('1');
    expect(request.request.params.get('lineId')).toBe('linea-210');
    expect(request.request.params.get('type')).toBe('Stopped');
    expect(request.request.params.get('status')).toBe('Closed');
    expect(request.request.params.get('acknowledged')).toBe('false');
    expect(request.request.params.get('from')).toBe('2026-12-01T04:00:00.000Z');
    expect(request.request.params.get('to')).toBe('2026-12-16T04:00:00.000Z');
    request.flush(page([]));
    await settle();

    expect(text()).toContain('Ninguna alerta coincide con los filtros');
    findButton('Quitar filtros', root()).click();
    await settle();
    expect(expectList().request.params.keys().sort()).toEqual(['page', 'pageSize']);
  });

  it('con el rango invertido no consulta y lo avisa', async () => {
    expectList().flush(page([]));
    await settle();
    typeInto(inputByLabel('Desde', root()), '2026-12-10');
    typeInto(inputByLabel('Hasta', root()), '2026-12-01');
    await settle();
    expect(text()).toContain('La fecha "hasta" no puede ser anterior a la fecha "desde".');
    http.expectNone((request) => request.url === `${TEST_API}/admin/alerts`);
  });

  it('el operador atiende una alerta cerrada y se recarga la página', async () => {
    expectList().flush(page([closed]));
    await settle();
    root()
      .querySelector<HTMLButtonElement>('[aria-label="Atender la alerta del Int. 27"]')!
      .click();
    await settle();
    findButton('Marcar como atendida', dialogElement()!).click();
    await settle();
    const acknowledge = http.expectOne(`${TEST_API}/admin/alerts/alerta-9/acknowledge`);
    expect(acknowledge.request.body).toEqual({ note: null });
    acknowledge.flush({ ...closed, acknowledgedAt: '2026-12-15T14:05:00Z' });
    await settle();
    await settle();
    expectList().flush(
      page([{ ...closed, acknowledgedAt: '2026-12-15T14:05:00Z', acknowledgedByName: 'Operador' }]),
    );
    await settle();
    expect(text()).toContain('Alerta del Int. 27 marcada como atendida.');
    expect(text()).toContain('Atendida por Operador');
    expect(document.activeElement?.textContent).toContain(
      'Alerta del Int. 27 marcada como atendida.',
    );
  });

  it('al cancelar devuelve el foco al botón Atender', async () => {
    expectList().flush(page([closed]));
    await settle();
    const attend = () =>
      root().querySelector<HTMLButtonElement>('[aria-label="Atender la alerta del Int. 27"]');
    attend()!.click();
    await settle();
    findButton('Cancelar', dialogElement()!).click();
    await settle();
    await settle();
    expectList().flush(page([closed]));
    await settle();
    expect(document.activeElement).toBe(attend());
  });

  it('la duración de una alerta abierta usa la hora del servidor', async () => {
    const session = TestBed.inject(SessionStore) as unknown as {
      serverClockOffsetMs: WritableSignal<number>;
    };
    session.serverClockOffsetMs.set(25 * 60_000);
    expectList().flush(page([alertResponse({ startedAt: new Date().toISOString() })]));
    await settle();
    expect(text()).toContain('25 min');
  });

  it('muestra el error y permite reintentar', async () => {
    expectList().flush(null, { status: 500, statusText: 'Error' });
    await settle();
    findButton('Reintentar', root()).click();
    await settle();
    expectList().flush(page([]));
    await settle();
    expect(text()).toContain('Aún no hay alertas');
  });
});
