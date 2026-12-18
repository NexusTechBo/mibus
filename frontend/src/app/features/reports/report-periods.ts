import { addDays, daysUntil } from '../../shared/format/date-time';

export const MAX_REPORT_DAYS = 92;

export type ReportPeriodKey =
  'today' | 'yesterday' | 'thisWeek' | 'lastWeek' | 'thisMonth' | 'custom';

export interface ReportRange {
  from: string;
  to: string;
}

export const REPORT_PERIODS: readonly { key: ReportPeriodKey; label: string }[] = [
  { key: 'today', label: 'Hoy' },
  { key: 'yesterday', label: 'Ayer' },
  { key: 'thisWeek', label: 'Esta semana' },
  { key: 'lastWeek', label: 'Semana pasada' },
  { key: 'thisMonth', label: 'Este mes' },
  { key: 'custom', label: 'Personalizado' },
];

const DATE_ONLY_PATTERN = /^(\d{4})-(\d{2})-(\d{2})$/;

const MONTHS = [
  'enero',
  'febrero',
  'marzo',
  'abril',
  'mayo',
  'junio',
  'julio',
  'agosto',
  'septiembre',
  'octubre',
  'noviembre',
  'diciembre',
];

const WEEKDAYS = ['domingo', 'lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado'];
const SHORT_WEEKDAYS = ['Dom', 'Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb'];

interface DateParts {
  year: number;
  month: number;
  day: number;
  weekday: number;
}

function parts(date: string): DateParts | null {
  const match = DATE_ONLY_PATTERN.exec(date);
  if (!match) {
    return null;
  }
  const [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])];
  const value = new Date(Date.UTC(year, month - 1, day));
  if (
    value.getUTCFullYear() !== year ||
    value.getUTCMonth() !== month - 1 ||
    value.getUTCDate() !== day
  ) {
    return null;
  }
  return { year, month, day, weekday: value.getUTCDay() };
}

export function isDateOnly(value: string): boolean {
  return parts(value) !== null;
}

function mondayOf(date: string): string {
  const weekday = parts(date)?.weekday ?? 1;
  return addDays(date, -((weekday + 6) % 7)) ?? date;
}

export function presetRange(key: Exclude<ReportPeriodKey, 'custom'>, today: string): ReportRange {
  switch (key) {
    case 'today':
      return { from: today, to: today };
    case 'yesterday': {
      const yesterday = addDays(today, -1) ?? today;
      return { from: yesterday, to: yesterday };
    }
    case 'thisWeek':
      return { from: mondayOf(today), to: today };
    case 'lastWeek': {
      const monday = addDays(mondayOf(today), -7) ?? today;
      return { from: monday, to: addDays(monday, 6) ?? monday };
    }
    case 'thisMonth':
      return { from: `${today.slice(0, 8)}01`, to: today };
  }
}

export function rangeDays(range: ReportRange): number | null {
  const days = daysUntil(range.to, range.from);
  return days === null ? null : days + 1;
}

export function customRangeError(range: ReportRange, today: string): string | null {
  if (range.from === '' || range.to === '') {
    return 'Elija las fechas "desde" y "hasta".';
  }
  if (!isDateOnly(range.from) || !isDateOnly(range.to)) {
    return 'Escriba fechas válidas.';
  }
  if (range.from > range.to) {
    return 'La fecha "desde" no puede ser posterior a "hasta".';
  }
  if (range.to > today) {
    return 'La fecha "hasta" no puede ser posterior a hoy.';
  }
  const days = rangeDays(range) ?? 0;
  if (days > MAX_REPORT_DAYS) {
    return `El periodo puede tener como máximo ${MAX_REPORT_DAYS} días (eligió ${days}).`;
  }
  return null;
}

export function formatDayName(date: string): string {
  const value = parts(date);
  if (!value) {
    return date;
  }
  const weekday = WEEKDAYS[value.weekday];
  return `${weekday.charAt(0).toUpperCase()}${weekday.slice(1)} ${value.day} de ${MONTHS[value.month - 1]}`;
}

export function formatShortDay(date: string): string {
  const value = parts(date);
  return value ? `${SHORT_WEEKDAYS[value.weekday]} ${value.day}` : date;
}

export function formatDayMonth(date: string): string {
  const value = parts(date);
  return value ? `${value.day} de ${MONTHS[value.month - 1]}` : date;
}

export function formatRange(range: ReportRange): string {
  const from = parts(range.from);
  const to = parts(range.to);
  if (!from || !to) {
    return '';
  }
  if (range.from === range.to) {
    return `${formatDayName(range.from)} de ${from.year}`;
  }
  if (from.year === to.year && from.month === to.month) {
    return `Del ${from.day} al ${to.day} de ${MONTHS[to.month - 1]} de ${to.year}`;
  }
  if (from.year === to.year) {
    return `Del ${from.day} de ${MONTHS[from.month - 1]} al ${to.day} de ${MONTHS[to.month - 1]} de ${to.year}`;
  }
  return `Del ${from.day} de ${MONTHS[from.month - 1]} de ${from.year} al ${to.day} de ${MONTHS[to.month - 1]} de ${to.year}`;
}

export function isMonday(date: string): boolean {
  return parts(date)?.weekday === 1;
}
