import { formatLaPaz, formatLongDateLaPaz, formatTimeLaPaz } from './date-time';
import { BsPipe, LaPazPipe } from './format.pipes';
import { formatBs } from './money';

describe('formatBs', () => {
  it('muestra centavos como bolivianos con coma decimal', () => {
    expect(formatBs(300)).toBe('Bs 3,00');
    expect(formatBs(150)).toBe('Bs 1,50');
    expect(formatBs(5)).toBe('Bs 0,05');
    expect(formatBs(0)).toBe('Bs 0,00');
  });

  it('agrupa los miles con punto', () => {
    expect(formatBs(123456)).toBe('Bs 1.234,56');
    expect(formatBs(10000000)).toBe('Bs 100.000,00');
  });

  it('muestra el signo de los montos negativos', () => {
    expect(formatBs(-450)).toBe('-Bs 4,50');
  });

  it('muestra una raya sin monto', () => {
    expect(formatBs(null)).toBe('—');
    expect(formatBs(undefined)).toBe('—');
    expect(formatBs(Number.NaN)).toBe('—');
  });

  it('se usa como pipe', () => {
    expect(new BsPipe().transform(450)).toBe('Bs 4,50');
  });
});

describe('fechas en America/La_Paz', () => {
  it('convierte UTC a la hora de Bolivia (UTC-4)', () => {
    expect(formatLaPaz('2026-11-28T14:42:00Z')).toBe('28/11/2026 10:42');
    expect(formatLaPaz('2026-11-28T14:42:00Z', 'date')).toBe('28/11/2026');
    expect(formatLaPaz('2026-11-28T14:42:00Z', 'time')).toBe('10:42');
  });

  it('cambia de día cuando corresponde a La Paz y no a UTC', () => {
    expect(formatLaPaz('2026-12-01T02:30:00Z')).toBe('30/11/2026 22:30');
  });

  it('acepta Date y offsets explícitos', () => {
    expect(formatLaPaz(new Date('2026-06-15T12:00:00Z'), 'time')).toBe('08:00');
    expect(formatLaPaz('2026-06-15T12:00:00+00:00', 'time')).toBe('08:00');
  });

  it('muestra una raya con valores inválidos', () => {
    expect(formatLaPaz('no es fecha')).toBe('—');
    expect(formatLaPaz(null)).toBe('—');
    expect(formatTimeLaPaz('x')).toBe('—');
  });

  it('incluye segundos en la hora detallada', () => {
    expect(formatTimeLaPaz('2026-11-28T14:42:07Z')).toBe('10:42:07');
  });

  it('se usa como pipe', () => {
    expect(new LaPazPipe().transform('2026-11-28T14:42:00Z', 'date')).toBe('28/11/2026');
  });
});

describe('formatLongDateLaPaz', () => {
  it('muestra el día de la semana y la fecha en La Paz', () => {
    expect(formatLongDateLaPaz('2026-11-28T14:42:00Z')).toBe('Sábado 28 de noviembre');
    expect(formatLongDateLaPaz('2026-12-01T02:30:00Z')).toBe('Lunes 30 de noviembre');
    expect(formatLongDateLaPaz(null)).toBe('—');
  });
});
