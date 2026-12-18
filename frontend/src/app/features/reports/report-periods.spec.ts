import { laPazToday } from '../../shared/format/date-time';
import {
  customRangeError,
  formatDayName,
  formatRange,
  formatShortDay,
  presetRange,
  rangeDays,
} from './report-periods';

describe('periodos del reporte', () => {
  it('Hoy y Ayer son un solo día de La Paz, también al cambiar de mes y de año', () => {
    expect(presetRange('today', '2026-12-18')).toEqual({ from: '2026-12-18', to: '2026-12-18' });
    expect(presetRange('yesterday', '2026-12-01')).toEqual({
      from: '2026-11-30',
      to: '2026-11-30',
    });
    expect(presetRange('yesterday', '2027-01-01')).toEqual({
      from: '2026-12-31',
      to: '2026-12-31',
    });
  });

  it('Esta semana empieza el lunes y llega hasta hoy', () => {
    expect(presetRange('thisWeek', '2026-12-18')).toEqual({ from: '2026-12-14', to: '2026-12-18' });
    expect(presetRange('thisWeek', '2026-12-14')).toEqual({ from: '2026-12-14', to: '2026-12-14' });
    expect(presetRange('thisWeek', '2026-12-20')).toEqual({ from: '2026-12-14', to: '2026-12-20' });
    expect(presetRange('thisWeek', '2027-01-01')).toEqual({ from: '2026-12-28', to: '2027-01-01' });
  });

  it('Semana pasada va de lunes a domingo', () => {
    expect(presetRange('lastWeek', '2026-12-18')).toEqual({ from: '2026-12-07', to: '2026-12-13' });
    expect(presetRange('lastWeek', '2026-12-14')).toEqual({ from: '2026-12-07', to: '2026-12-13' });
    expect(presetRange('lastWeek', '2026-12-20')).toEqual({ from: '2026-12-07', to: '2026-12-13' });
  });

  it('Este mes va del día 1 hasta hoy', () => {
    expect(presetRange('thisMonth', '2026-12-18')).toEqual({
      from: '2026-12-01',
      to: '2026-12-18',
    });
    expect(presetRange('thisMonth', '2026-12-01')).toEqual({
      from: '2026-12-01',
      to: '2026-12-01',
    });
  });

  it('hoy es el día de La Paz aunque en UTC ya sea mañana', () => {
    const today = laPazToday(Date.parse('2026-12-19T03:30:00Z'));
    expect(today).toBe('2026-12-18');
    expect(presetRange('today', today).from).toBe('2026-12-18');
  });

  it('cuenta los días con ambas fechas incluidas', () => {
    expect(rangeDays({ from: '2026-12-18', to: '2026-12-18' })).toBe(1);
    expect(rangeDays({ from: '2026-12-01', to: '2026-12-31' })).toBe(31);
  });

  it('valida el periodo personalizado: completo, ordenado, hasta hoy y de 92 días como máximo', () => {
    const today = '2026-12-18';
    expect(customRangeError({ from: '', to: '2026-12-18' }, today)).toBe(
      'Elija las fechas "desde" y "hasta".',
    );
    expect(customRangeError({ from: '2026-02-30', to: '2026-03-01' }, today)).toBe(
      'Escriba fechas válidas.',
    );
    expect(customRangeError({ from: '2026-12-10', to: '2026-12-09' }, today)).toBe(
      'La fecha "desde" no puede ser posterior a "hasta".',
    );
    expect(customRangeError({ from: '2026-12-10', to: '2026-12-19' }, today)).toBe(
      'La fecha "hasta" no puede ser posterior a hoy.',
    );
    expect(customRangeError({ from: '2026-09-18', to: '2026-12-18' }, today)).toBeNull();
    expect(customRangeError({ from: '2026-09-17', to: '2026-12-18' }, today)).toBe(
      'El periodo puede tener como máximo 92 días (eligió 93).',
    );
    expect(customRangeError({ from: '2026-12-18', to: '2026-12-18' }, today)).toBeNull();
  });

  it('describe el periodo en español', () => {
    expect(formatRange({ from: '2026-12-18', to: '2026-12-18' })).toBe(
      'Viernes 18 de diciembre de 2026',
    );
    expect(formatRange({ from: '2026-12-14', to: '2026-12-18' })).toBe(
      'Del 14 al 18 de diciembre de 2026',
    );
    expect(formatRange({ from: '2026-11-30', to: '2026-12-06' })).toBe(
      'Del 30 de noviembre al 6 de diciembre de 2026',
    );
    expect(formatRange({ from: '2026-12-28', to: '2027-01-03' })).toBe(
      'Del 28 de diciembre de 2026 al 3 de enero de 2027',
    );
    expect(formatRange({ from: '', to: '' })).toBe('');
    expect(formatDayName('2026-12-16')).toBe('Miércoles 16 de diciembre');
    expect(formatShortDay('2026-12-19')).toBe('Sáb 19');
  });
});
