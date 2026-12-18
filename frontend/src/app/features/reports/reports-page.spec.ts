import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { WritableSignal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { LineResponse } from '../../api/models/line-response';
import { SessionStore } from '../../core/auth/session.store';
import { BusOperationsResponse } from '../../api/models/bus-operations-response';
import { UserRole } from '../../api/models/user-role';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { FILE_SAVER } from '../../shared/files/file-saver';
import {
  bodyText,
  fakeLineSelection,
  findButton,
  inputByLabel,
  LINE_105,
  operationsReport,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { ReportsPage } from './reports-page';

const NOW = Date.parse('2026-12-18T14:00:00Z');

describe('ReportsPage', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<ReportsPage>;
  let saved: { blob: Blob; filename: string }[];

  const element = () => fixture.nativeElement as HTMLElement;
  const expectReport = () =>
    http.expectOne((request) => request.url === `${TEST_API}/admin/reports/operations`);
  const expectExport = () =>
    http.expectOne((request) => request.url === `${TEST_API}/admin/reports/operations/export`);
  const params = (request: TestRequest) => ({
    from: request.request.params.get('from'),
    to: request.request.params.get('to'),
    lineId: request.request.params.get('lineId'),
  });
  const words = (node: Element) => {
    const walker = document.createTreeWalker(node, NodeFilter.SHOW_TEXT);
    const parts: string[] = [];
    while (walker.nextNode()) {
      const text = walker.currentNode.textContent?.replace(/\s+/g, ' ').trim();
      if (text) {
        parts.push(text);
      }
    }
    return parts.join(' ');
  };
  const flushAsync = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((resolve) => setTimeout(resolve, 0));
      await settle();
    }
  };

  async function render(
    role: UserRole = 'TenantAdmin',
    options: { line?: LineResponse | null; offsetMs?: number } = {},
  ) {
    saved = [];
    TestBed.configureTestingModule({
      providers: [
        ...providePanelTesting(role, options.line === undefined ? LINE_105 : options.line),
        {
          provide: FILE_SAVER,
          useValue: (blob: Blob, filename: string) => saved.push({ blob, filename }),
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    clockOffset().set(options.offsetMs ?? 0);
    fixture = TestBed.createComponent(ReportsPage);
    await settle();
  }

  function clockOffset(): WritableSignal<number> {
    return TestBed.inject(SessionStore).serverClockOffsetMs as WritableSignal<number>;
  }

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
  });

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  it('por defecto pide esta semana, desde el lunes, de la línea del selector y muestra los indicadores', async () => {
    await render();
    const request = expectReport();
    expect(params(request)).toEqual({ from: '2026-12-14', to: '2026-12-18', lineId: LINE_105.id });
    expect(bodyText()).toContain('Calculando el reporte…');
    request.flush(operationsReport());
    await settle();

    expect(bodyText()).toContain(
      'Del 14 al 18 de diciembre de 2026 · Línea 105 · Sindicato Central',
    );
    const cards = [
      ...element().querySelectorAll('[aria-label="Indicadores del periodo"] > div'),
    ].map(words);
    expect(cards).toEqual([
      'Vueltas completas 612 9 incompletas · 0 sin medir',
      'Horas en ruta 684 h 8.123,4 km recorridos',
      'Frecuencia (mediana) 7,4 min entre buses al pasar por la mitad de la ruta',
      'Tiempo medio de vuelta Ida 52,3 min Vuelta 49,0 min',
      'Turnos 120 18 buses · 21 choferes',
      'Alertas 23 12 fuera de ruta · 8 detenidos · 3 sin señal',
    ]);
    expect(bodyText()).not.toContain('en curso o sin medir');
  });

  it('espera las líneas antes de pedir el reporte, para no calcular toda la central de más', async () => {
    saved = [];
    const lines = fakeLineSelection(null);
    lines.isLoading.set(true);
    TestBed.configureTestingModule({
      providers: [...providePanelTesting(), { provide: LineSelectionStore, useValue: lines }],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ReportsPage);
    await settle();
    http.expectNone(`${TEST_API}/admin/reports/operations`);

    lines.select(LINE_105.id);
    lines.isLoading.set(false);
    await settle();
    expect(params(expectReport()).lineId).toBe(LINE_105.id);
  });

  it('dibuja las vueltas por día como barras accesibles con una tabla alternativa', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();

    const chart = element().querySelector('[role="img"]')!;
    expect(chart.getAttribute('aria-label')).toBe(
      'Vueltas completas por día del lunes 14 de diciembre al viernes 18 de diciembre; el máximo es el jueves 17 de diciembre con 99.',
    );
    const bars = [...chart.children].map(words);
    expect(bars).toEqual(['94 Lun 14', '91 Mar 15', '96 Mié 16', '99 Jue 17', '57 Vie 18']);
    expect(bodyText()).toContain('Hoy: día en curso.');

    const rows = [...element().querySelectorAll('details tbody tr')].map(words);
    expect(rows[0]).toBe('Lunes 14 de diciembre 94 1 100 h 1.200,0 km 4');
    expect(rows).toHaveLength(5);
  });

  it('muestra la frecuencia por franja de cada sentido', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();
    const section = element().querySelector('[aria-labelledby="frecuencia-por-franja"]')!;
    const text = words(section);
    expect(text).toContain('Ida');
    expect(text).toContain('Pico de la mañana (06:00–09:00) cada 5,8 min');
    expect(text).toContain('40 separaciones medidas');
    expect(text).toContain('Pico de la tarde (17:00–21:00) cada 9,6 min');
  });

  it('lista la operación por bus y por chofer', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();

    const busTable = element().querySelector('[aria-labelledby="reporte-por-bus"] table')!;
    const headers = [...busTable.querySelectorAll('th[scope="col"]')].map((th) =>
      th.textContent?.trim(),
    );
    expect(headers).not.toContain('Línea');
    const busRows = [...busTable.querySelectorAll('tbody tr')];
    expect(words(busRows[1])).toBe('22 4321CBA Pablo Gutiérrez, Hugo Torrico 31 2 40 h 462,5 km 6');
    expect(busRows[1].lastElementChild?.classList).toContain('text-danger');
    expect(busRows[0].lastElementChild?.classList).not.toContain('text-danger');

    const driverRow = element().querySelector('[aria-labelledby="reporte-por-chofer"] tbody tr')!;
    expect(words(driverRow)).toBe('Pablo Gutiérrez 22 5 20 1 25 h 300,0 km 4');
  });

  it('con "Todas las líneas" no manda lineId y muestra la línea de cada bus y franja', async () => {
    await render('TenantOperator');
    expectReport().flush(operationsReport());
    await settle();
    typeInto(inputByLabel('Línea'), '');
    await settle();
    const request = expectReport();
    expect(params(request).lineId).toBeNull();
    request.flush(operationsReport({ lineId: null, lineCode: null }));
    await settle();
    expect(bodyText()).toContain('Todas las líneas');
    const headers = [
      ...element().querySelectorAll('[aria-labelledby="reporte-por-bus"] th[scope="col"]'),
    ].map((th) => th.textContent?.trim());
    expect(headers).toContain('Línea');
    expect(bodyText()).toContain('Línea 105 · Ida');
  });

  it('calcula los periodos con el día de La Paz', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();

    const cases: [string, string, string][] = [
      ['today', '2026-12-18', '2026-12-18'],
      ['yesterday', '2026-12-17', '2026-12-17'],
      ['lastWeek', '2026-12-07', '2026-12-13'],
      ['thisMonth', '2026-12-01', '2026-12-18'],
    ];
    for (const [period, from, to] of cases) {
      typeInto(inputByLabel('Periodo'), period);
      await settle();
      const request = expectReport();
      expect(params(request), period).toEqual({ from, to, lineId: LINE_105.id });
      request.flush(operationsReport({ from, to }));
      await settle();
    }
  });

  it('en Personalizado parte del periodo elegido, valida los 92 días y no consulta con un rango inválido', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();

    typeInto(inputByLabel('Periodo'), 'custom');
    await settle();
    http.expectNone(`${TEST_API}/admin/reports/operations`);
    expect(inputByLabel('Desde').value).toBe('2026-12-14');
    expect(inputByLabel('Hasta').value).toBe('2026-12-18');
    expect(inputByLabel('Hasta').getAttribute('max')).toBe('2026-12-18');

    typeInto(inputByLabel('Desde'), '2026-09-17');
    await settle();
    expect(bodyText()).toContain('El periodo puede tener como máximo 92 días (eligió 93).');
    expect(inputByLabel('Desde').getAttribute('aria-invalid')).toBe('true');
    expect(findButton('Exportar Excel').disabled).toBe(true);
    http.expectNone(`${TEST_API}/admin/reports/operations`);

    typeInto(inputByLabel('Desde'), '2026-09-18');
    await settle();
    const request = expectReport();
    expect(params(request)).toEqual({ from: '2026-09-18', to: '2026-12-18', lineId: LINE_105.id });
    request.flush(operationsReport());
    await settle();
    expect(bodyText()).toContain('Del 18 de septiembre al 18 de diciembre de 2026');
  });

  it('guía con un estado vacío si no hubo operación', async () => {
    await render();
    const base = operationsReport();
    expectReport().flush(
      operationsReport({
        totals: {
          ...base.totals,
          completedTrips: 0,
          incompleteTrips: 0,
          unmeasuredTrips: 0,
          serviceMinutes: 0,
          distanceKm: 0,
          shifts: 0,
          buses: 0,
          drivers: 0,
          alerts: { offRoute: 0, stopped: 0, noSignal: 0 },
        },
        days: base.days.map((day) => ({ ...day, completedTrips: 0 })),
        headways: [],
        buses: [],
        drivers: [],
      }),
    );
    await settle();
    expect(bodyText()).toContain('Sin operación en este periodo');
    expect(bodyText()).toContain('(del 14 al 18 de diciembre de 2026)');
    expect(element().querySelector('[role="img"]')).toBeNull();
  });

  it('avisa las vueltas que todavía no se midieron', async () => {
    await render();
    const base = operationsReport();
    expectReport().flush(operationsReport({ totals: { ...base.totals, unmeasuredTrips: 14 } }));
    await settle();
    expect(bodyText()).toContain('14 vueltas siguen en curso o sin medir');
    expect(bodyText()).toContain('se miden unos 35 min después de terminar');
  });

  it('muestra el 400 del periodo y permite reintentar', async () => {
    await render();
    expectReport().flush(
      {
        title: 'Datos inválidos',
        errors: { to: ['La fecha "hasta" no puede ser posterior a hoy.'] },
      },
      { status: 400, statusText: 'Bad Request' },
    );
    await settle();
    expect(bodyText()).toContain('La fecha "hasta" no puede ser posterior a hoy.');
    findButton('Reintentar').click();
    await settle();
    expectReport().flush(operationsReport());
    await settle();
    expect(bodyText()).toContain('Vueltas completas');
  });

  it('con un 404 de la línea ofrece ver todas las líneas', async () => {
    await render();
    expectReport().flush(null, { status: 404, statusText: 'Not Found' });
    await settle();
    expect(bodyText()).toContain('La línea elegida ya no existe o no pertenece a la central.');
    expect(queryButton('Reintentar')).toBeNull();
    findButton('Ver todas las líneas').click();
    await settle();
    const request = expectReport();
    expect(params(request).lineId).toBeNull();
    request.flush(operationsReport({ lineId: null, lineCode: null }));
  });

  it('exporta el Excel con el nombre del Content-Disposition', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();

    findButton('Exportar Excel').click();
    await settle();
    expect(findButton('Exportando…').disabled).toBe(true);
    const request = expectExport();
    expect(params(request)).toEqual({ from: '2026-12-14', to: '2026-12-18', lineId: LINE_105.id });
    expect(request.request.responseType).toBe('blob');
    const file = new Blob(['xlsx']);
    request.flush(file, {
      headers: {
        'Content-Disposition':
          "attachment; filename=operacion_105_2026-12-14_2026-12-18.xlsx; filename*=UTF-8''operacion_105_2026-12-14_2026-12-18.xlsx",
      },
    });
    await flushAsync();
    expect(saved).toEqual([{ blob: file, filename: 'operacion_105_2026-12-14_2026-12-18.xlsx' }]);
    expect(bodyText()).toContain('Se descargó operacion_105_2026-12-14_2026-12-18.xlsx.');
    expect(findButton('Exportar Excel').disabled).toBe(false);
  });

  it('si no puede leer el Content-Disposition usa un nombre por defecto', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();
    findButton('Exportar Excel').click();
    await settle();
    expectExport().flush(new Blob(['xlsx']));
    await flushAsync();
    expect(saved.map((item) => item.filename)).toEqual([
      'operacion_105_2026-12-14_2026-12-18.xlsx',
    ]);
  });

  it('muestra el error de la exportación aunque venga como Blob', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();
    findButton('Exportar Excel').click();
    await settle();
    expectExport().flush(
      new Blob([JSON.stringify({ errors: { to: ['El periodo tiene más de 92 días.'] } })]),
      { status: 400, statusText: 'Bad Request' },
    );
    await flushAsync();
    expect(saved).toEqual([]);
    expect(bodyText()).toContain(
      'No se pudo exportar el reporte. El periodo tiene más de 92 días.',
    );
  });

  it('con muchos buses muestra los primeros 50 y permite ver todos', async () => {
    await render();
    const bus = operationsReport().buses[0];
    const buses: BusOperationsResponse[] = Array.from({ length: 60 }, (_, index) => ({
      ...bus,
      busId: `bus-${index}`,
      internalNumber: String(index + 1),
    }));
    expectReport().flush(operationsReport({ buses }));
    await settle();
    const rows = () =>
      element().querySelectorAll('[aria-labelledby="reporte-por-bus"] tbody tr').length;
    expect(rows()).toBe(50);
    findButton('Mostrar los 60 buses').click();
    await settle();
    expect(rows()).toBe(60);
  });

  it('una respuesta vieja no pisa a la nueva: cambiar de periodo cancela la consulta en curso', async () => {
    await render();
    const old = expectReport();
    typeInto(inputByLabel('Periodo'), 'today');
    await settle();
    expect(old.cancelled).toBe(true);
    const current = expectReport();
    expect(params(current)).toEqual({ from: '2026-12-18', to: '2026-12-18', lineId: LINE_105.id });
    current.flush(operationsReport({ from: '2026-12-18', to: '2026-12-18' }));
    await settle();
    expect(bodyText()).toContain('Viernes 18 de diciembre de 2026 · Línea 105');
    expect(element().querySelector('p.sr-only[aria-live]')?.textContent?.trim()).toBe(
      'Reporte actualizado: Viernes 18 de diciembre de 2026',
    );
  });

  it('no avisa la descarga de un periodo que ya no está elegido', async () => {
    await render();
    expectReport().flush(operationsReport());
    await settle();
    findButton('Exportar Excel').click();
    await settle();
    const download = expectExport();
    typeInto(inputByLabel('Periodo'), 'yesterday');
    await settle();
    const report = expectReport();
    download.flush(new Blob(['xlsx']), {
      headers: { 'Content-Disposition': 'attachment; filename=semana.xlsx' },
    });
    await flushAsync();
    expect(saved.map((item) => item.filename)).toEqual(['semana.xlsx']);
    expect(bodyText()).not.toContain('Se descargó');
    report.flush(operationsReport());
  });

  it('usa la hora del servidor: con +2 h a las 23:30 de La Paz "Hoy" ya es el día siguiente', async () => {
    vi.setSystemTime(Date.parse('2026-12-19T03:30:00Z'));
    await render('TenantAdmin', { offsetMs: 2 * 60 * 60 * 1000 });
    expect(params(expectReport())).toEqual({
      from: '2026-12-14',
      to: '2026-12-19',
      lineId: LINE_105.id,
    });
  });

  it('si cambia el desfase del reloj del servidor con la página abierta, recalcula "Hoy"', async () => {
    vi.setSystemTime(Date.parse('2026-12-19T03:30:00Z'));
    await render();
    const first = expectReport();
    expect(params(first).to).toBe('2026-12-18');
    first.flush(operationsReport());
    await settle();
    clockOffset().set(2 * 60 * 60 * 1000);
    await settle();
    expect(params(expectReport()).to).toBe('2026-12-19');
  });

  it('pasada la medianoche con la página abierta, "Esta semana" y el máximo de Personalizado siguen al día nuevo', async () => {
    vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] });
    vi.setSystemTime(Date.parse('2026-12-19T03:59:30Z'));
    await render();
    const before = expectReport();
    expect(params(before).to).toBe('2026-12-18');
    before.flush(operationsReport());
    await settle();

    vi.advanceTimersByTime(60_000);
    await settle();
    const after = expectReport();
    expect(params(after)).toEqual({ from: '2026-12-14', to: '2026-12-19', lineId: LINE_105.id });
    after.flush(operationsReport({ to: '2026-12-19' }));
    await settle();

    typeInto(inputByLabel('Periodo'), 'custom');
    await settle();
    expect(inputByLabel('Hasta').getAttribute('max')).toBe('2026-12-19');
  });

  it('si la línea elegida no está entre las líneas activas pide toda la central', async () => {
    await render('TenantAdmin', {
      line: { id: 'linea-vieja', code: '999', name: 'Desactivada', active: false } as LineResponse,
    });
    const request = expectReport();
    expect(params(request).lineId).toBeNull();
    request.flush(operationsReport({ lineId: null, lineCode: null }));
    await settle();
    expect(bodyText()).toContain('Todas las líneas');
  });

  it('las barras se miden sin el rótulo: 90 % y 100 % se distinguen', async () => {
    await render();
    const base = operationsReport();
    expectReport().flush(
      operationsReport({
        days: [
          { ...base.days[0], completedTrips: 90 },
          { ...base.days[1], completedTrips: 100 },
        ],
      }),
    );
    await settle();
    const heights = [
      ...element().querySelectorAll<HTMLElement>('[role="img"] .absolute.bottom-0'),
    ].map((bar) => bar.style.height);
    expect(heights).toEqual(['90%', '100%']);
  });
});
