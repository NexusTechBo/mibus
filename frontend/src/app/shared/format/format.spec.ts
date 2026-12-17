import {
  addDays,
  daysUntil,
  formatDateOnly,
  formatDuration,
  formatLaPaz,
  formatLongDateLaPaz,
  formatTimeLaPaz,
  isoToLaPazLocal,
  laPazDayStartIso,
  laPazLocalToIso,
  laPazToday,
} from './date-time';
import { formatKm } from './distance';
import { BsPipe, LaPazPipe } from './format.pipes';
import { formatBs, formatBsAmount, parseBs } from './money';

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

describe('días de La Paz', () => {
  it('toma el día de hoy en La Paz y no en UTC', () => {
    expect(laPazToday(Date.parse('2026-12-16T02:30:00Z'))).toBe('2026-12-15');
    expect(laPazToday(Date.parse('2026-12-16T04:30:00Z'))).toBe('2026-12-16');
  });

  it('convierte el inicio de un día de La Paz a UTC', () => {
    expect(laPazDayStartIso('2026-12-15')).toBe('2026-12-15T04:00:00.000Z');
    expect(laPazDayStartIso('15/12/2026')).toBeNull();
  });

  it('suma días y cuenta los que faltan', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(daysUntil('2027-01-14', '2026-12-15')).toBe(30);
    expect(daysUntil('2026-12-14', '2026-12-15')).toBe(-1);
  });

  it('muestra una fecha sin hora tal cual, sin pasarla por la zona horaria', () => {
    expect(formatDateOnly('2027-03-01')).toBe('01/03/2027');
    expect(formatDateOnly(null)).toBe('—');
  });

  it('muestra la duración en horas y minutos', () => {
    expect(formatDuration('2026-12-15T12:00:00Z', '2026-12-15T14:15:00Z')).toBe('2 h 15 min');
    expect(formatDuration('2026-12-15T12:00:00Z', '2026-12-15T12:40:00Z')).toBe('40 min');
  });
});

describe('formatKm', () => {
  it('muestra metros como kilómetros con un decimal', () => {
    expect(formatKm(12345)).toBe('12,3 km');
    expect(formatKm(null)).toBe('—');
  });
});

describe('parseBs', () => {
  it('acepta coma o punto decimal y devuelve centavos', () => {
    expect(parseBs('3')).toBe(300);
    expect(parseBs('3,5')).toBe(350);
    expect(parseBs('3,50')).toBe(350);
    expect(parseBs('3.50')).toBe(350);
    expect(parseBs(' Bs 2,90 ')).toBe(290);
    expect(parseBs('0,05')).toBe(5);
  });

  it('rechaza lo que no es un monto', () => {
    expect(parseBs('')).toBeNull();
    expect(parseBs('abc')).toBeNull();
    expect(parseBs('3,555')).toBeNull();
    expect(parseBs('-3')).toBeNull();
    expect(parseBs('3,')).toBeNull();
  });

  it('formatBsAmount escribe el monto para editarlo', () => {
    expect(formatBsAmount(350)).toBe('3,50');
    expect(formatBsAmount(null)).toBe('');
    expect(formatBsAmount(Number.NaN)).toBe('');
  });
});

describe('laPazLocalToIso', () => {
  it('convierte fecha y hora de La Paz a UTC', () => {
    expect(laPazLocalToIso('2026-12-20')).toBe('2026-12-20T04:00:00.000Z');
    expect(laPazLocalToIso('2026-12-20', '21:30')).toBe('2026-12-21T01:30:00.000Z');
  });

  it('rechaza fechas u horas inválidas', () => {
    expect(laPazLocalToIso('2026-02-30')).toBeNull();
    expect(laPazLocalToIso('2026-12-20', '24:00')).toBeNull();
    expect(laPazLocalToIso('')).toBeNull();
  });

  it('isoToLaPazLocal hace el camino inverso', () => {
    expect(isoToLaPazLocal('2026-12-21T01:30:00Z')).toEqual({ date: '2026-12-20', time: '21:30' });
    expect(isoToLaPazLocal(null)).toBeNull();
  });
});
