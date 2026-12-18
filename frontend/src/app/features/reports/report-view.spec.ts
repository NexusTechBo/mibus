import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { HeadwayResponse } from '../../api/models/headway-response';
import { OperationsDayResponse } from '../../api/models/operations-day-response';
import {
  alertBreakdown,
  contentDispositionFilename,
  dayBars,
  dayBarsDescription,
  defaultExportFilename,
  formatReportKm,
  formatServiceTime,
  headwayGroups,
  NO_LABEL,
  readBlobError,
  reportErrorMessage,
} from './report-view';

function day(date: string, completedTrips: number): OperationsDayResponse {
  return {
    date,
    completedTrips,
    incompleteTrips: 0,
    serviceMinutes: 0,
    distanceKm: 0,
    alerts: 0,
  };
}

function headway(
  lineCode: string,
  direction: HeadwayResponse['direction'],
  key: string,
  medianMinutes: number,
): HeadwayResponse {
  const bands: Record<string, [string, string, string]> = {
    '06-09': ['Pico de la mañana (06:00–09:00)', '06:00', '09:00'],
    '09-12': ['Media mañana (09:00–12:00)', '09:00', '12:00'],
    '17-21': ['Pico de la tarde (17:00–21:00)', '17:00', '21:00'],
  };
  const [label, fromLocal, toLocal] = bands[key];
  return {
    lineId: `linea-${lineCode}`,
    lineCode,
    direction,
    band: { key, label, fromLocal, toLocal },
    medianMinutes,
    samples: 12,
  };
}

describe('textos y gráficos del reporte', () => {
  it('muestra las horas en ruta según su tamaño y los km con un decimal', () => {
    expect(formatServiceTime(45)).toBe('45 min');
    expect(formatServiceTime(120)).toBe('2 h');
    expect(formatServiceTime(135)).toBe('2 h 15 min');
    expect(formatServiceTime(41_040)).toBe('684 h');
    expect(formatServiceTime(90_000)).toBe('1.500 h');
    expect(formatReportKm(1234.56)).toBe('1.234,6 km');
  });

  it('resume las alertas por tipo', () => {
    expect(alertBreakdown({ offRoute: 3, stopped: 1, noSignal: 0 })).toBe(
      '3 fuera de ruta · 1 detenido · 0 sin señal',
    );
  });

  it('arma las barras por día con la altura relativa al máximo y marca hoy', () => {
    const bars = dayBars(
      [day('2026-12-16', 50), day('2026-12-17', 100), day('2026-12-18', 0)],
      '2026-12-18',
    );
    expect(bars.map((bar) => bar.heightPercent)).toEqual([50, 100, 2]);
    expect(bars.map((bar) => bar.label)).toEqual(['Mié 16', 'Jue 17', 'Vie 18']);
    expect(bars.map((bar) => bar.valueLabel)).toEqual(['50', '100', '0']);
    expect(bars.map((bar) => bar.isToday)).toEqual([false, false, true]);
    expect(dayBars([day('2026-12-16', 0)], '2026-12-18')[0].heightPercent).toBe(0);
  });

  it('con más de 14 días solo rotula el primero y los lunes', () => {
    const days = Array.from({ length: 20 }, (_, index) =>
      day(`2026-11-${String(index + 1).padStart(2, '0')}`, index),
    );
    const bars = dayBars(days, '2026-12-18');
    expect(bars[0].label).toBe('Dom 1');
    expect(bars[1].label).toBe('Lun 2');
    expect(bars[2].label).toBe(NO_LABEL);
    expect(bars[8].label).toBe('Lun 9');
    expect(bars.every((bar) => bar.valueLabel === null)).toBe(true);
  });

  it('describe las barras para lectores de pantalla', () => {
    expect(
      dayBarsDescription([day('2026-12-14', 82), day('2026-12-15', 99), day('2026-12-16', 57)]),
    ).toBe(
      'Vueltas completas por día del lunes 14 de diciembre al miércoles 16 de diciembre; el máximo es el martes 15 de diciembre con 99.',
    );
    expect(dayBarsDescription([day('2026-12-18', 0)])).toBe(
      'Vueltas completas por día del viernes 18 de diciembre: ninguna.',
    );
  });

  it('agrupa la frecuencia por línea y sentido con las franjas en orden y sin datos donde falte', () => {
    const groups = headwayGroups(
      [
        headway('105', 'Outbound', '17-21', 10),
        headway('105', 'Outbound', '06-09', 5),
        headway('105', 'Inbound', '09-12', 7.5),
      ],
      false,
    );
    expect(groups.map((group) => group.title)).toEqual(['Ida', 'Vuelta']);
    expect(groups[0].bands.map((band) => [band.key, band.median, band.widthPercent])).toEqual([
      ['06-09', 5, 50],
      ['09-12', null, 0],
      ['17-21', 10, 100],
    ]);
    expect(groups[1].bands[1]).toMatchObject({ median: 7.5, samples: 12 });
    expect(headwayGroups([headway('210', 'Inbound', '06-09', 5)], true)[0].title).toBe(
      'Línea 210 · Vuelta',
    );
  });

  it('toma el nombre del archivo del Content-Disposition, con o sin codificación', () => {
    expect(
      contentDispositionFilename('attachment; filename=operacion_105_2026-12-14_2026-12-18.xlsx'),
    ).toBe('operacion_105_2026-12-14_2026-12-18.xlsx');
    expect(contentDispositionFilename('attachment; filename="operacion todas.xlsx"')).toBe(
      'operacion todas.xlsx',
    );
    expect(
      contentDispositionFilename(
        "attachment; filename=operacion_L_n.xlsx; filename*=UTF-8''operacion_L%C3%ADnea.xlsx",
      ),
    ).toBe('operacion_Línea.xlsx');
    expect(contentDispositionFilename("attachment; filename*=UTF-8''%E0%A4%A")).toBeNull();
    expect(contentDispositionFilename('attachment')).toBeNull();
    expect(contentDispositionFilename(null)).toBeNull();
    expect(defaultExportFilename(null, '2026-12-14', '2026-12-18')).toBe(
      'operacion_todas_2026-12-14_2026-12-18.xlsx',
    );
  });

  it('explica los 400 con el error del campo y los 404 de la línea', () => {
    expect(
      reportErrorMessage(
        new HttpErrorResponse({
          status: 400,
          error: { title: 'Datos inválidos', errors: { to: ['El periodo tiene más de 92 días.'] } },
        }),
      ),
    ).toBe('El periodo tiene más de 92 días.');
    expect(reportErrorMessage(new HttpErrorResponse({ status: 404, error: null }))).toContain(
      'La línea elegida ya no existe',
    );
    expect(reportErrorMessage(new HttpErrorResponse({ status: 0 }))).toContain(
      'No se pudo conectar',
    );
  });

  it('lee el error de una descarga que llegó como Blob', async () => {
    const error = new HttpErrorResponse({
      status: 400,
      headers: new HttpHeaders(),
      error: new Blob([JSON.stringify({ errors: { from: ['Fecha inválida.'] } })], {
        type: 'application/problem+json',
      }),
    });
    expect(reportErrorMessage(await readBlobError(error))).toBe('Fecha inválida.');
    const plain = new Error('x');
    expect(await readBlobError(plain)).toBe(plain);
  });
});
