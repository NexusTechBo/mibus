import { alertResponse } from '../../testing/panel-testing';
import { alertHistoryParams, alertDateRangeError, EMPTY_ALERT_FILTERS } from './alert-filters';
import {
  acknowledgementText,
  alertDetail,
  alertElapsed,
  alertHeadline,
  closeText,
} from './alert-labels';

const NOW = Date.parse('2026-12-15T14:00:00Z');

describe('textos de las alertas', () => {
  it('fuera de ruta dice la distancia máxima y desde cuándo', () => {
    const alert = alertResponse({ startedAt: '2026-12-15T13:54:00Z', peakOffRouteM: 1150 });
    expect(alertHeadline(alert, NOW)).toBe('Int. 27 fuera de ruta');
    expect(alertDetail(alert, NOW)).toBe('A 1,2 km del recorrido · hace 6 min');
    expect(alertDetail({ ...alert, peakOffRouteM: null }, NOW)).toBe('Desde hace 6 min');
  });

  it('detenido dice los minutos y el punto de referencia', () => {
    const alert = alertResponse({
      type: 'Stopped',
      startedAt: '2026-12-15T13:46:00Z',
      landmarkName: 'Plaza 14 de Septiembre',
    });
    expect(alertHeadline(alert, NOW)).toBe('Int. 27 detenido 14 min');
    expect(alertDetail(alert, NOW)).toBe('Cerca de Plaza 14 de Septiembre');
    expect(alertDetail({ ...alert, landmarkName: null }, NOW)).toBe('Desde las 09:46');
  });

  it('sin señal dice el chofer y la última señal en hora de La Paz', () => {
    const alert = alertResponse({ type: 'NoSignal', startedAt: '2026-12-15T12:30:00Z' });
    expect(alertHeadline(alert, NOW)).toBe('Int. 27 sin señal 1 h 30 min');
    expect(alertDetail(alert, NOW)).toBe('Juana Vargas · última señal a las 08:30');
  });

  it('la duración de una cerrada va hasta el cierre', () => {
    const alert = alertResponse({
      startedAt: '2026-12-15T13:00:00Z',
      closedAt: '2026-12-15T13:00:40Z',
      status: 'Closed',
      closeReason: 'Resolved',
    });
    expect(alertElapsed(alert, NOW)).toBe('menos de 1 min');
    expect(closeText(alert)).toBe('Se resolvió · 15/12/2026 09:00');
    expect(closeText({ ...alert, closeReason: 'ShiftEnded' })).toContain('Terminó el turno');
    expect(closeText(alertResponse())).toBe('Abierta');
  });

  it('quién la atendió', () => {
    expect(acknowledgementText(alertResponse())).toBeNull();
    expect(
      acknowledgementText(
        alertResponse({ acknowledgedAt: '2026-12-15T14:05:00Z', acknowledgedByName: 'Ana Rojas' }),
      ),
    ).toBe('Atendida por Ana Rojas el 15/12/2026 10:05');
  });
});

describe('filtros del historial de alertas', () => {
  it('sin filtros pide la página de 20', () => {
    expect(alertHistoryParams(EMPTY_ALERT_FILTERS, 1)).toEqual({ page: 1, pageSize: 20 });
  });

  it('arma los filtros con las fechas de La Paz (hasta excluye el día siguiente)', () => {
    expect(
      alertHistoryParams(
        {
          lineId: 'linea-105',
          type: 'Stopped',
          status: 'Closed',
          acknowledged: 'no',
          from: '2026-12-01',
          to: '2026-12-15',
        },
        3,
      ),
    ).toEqual({
      page: 3,
      pageSize: 20,
      lineId: 'linea-105',
      type: 'Stopped',
      status: 'Closed',
      acknowledged: false,
      from: '2026-12-01T04:00:00.000Z',
      to: '2026-12-16T04:00:00.000Z',
    });
    expect(
      alertHistoryParams({ ...EMPTY_ALERT_FILTERS, acknowledged: 'yes' }, 1).acknowledged,
    ).toBe(true);
  });

  it('avisa el rango invertido', () => {
    expect(alertDateRangeError({ from: '2026-12-10', to: '2026-12-09' })).toContain('no puede');
    expect(alertDateRangeError({ from: '2026-12-10', to: '' })).toBeNull();
  });
});
