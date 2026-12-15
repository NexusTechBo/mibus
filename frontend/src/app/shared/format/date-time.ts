export const DISPLAY_LOCALE = 'es-BO';
export const DISPLAY_TIME_ZONE = 'America/La_Paz';

const timeWithSecondsFormatter = new Intl.DateTimeFormat(DISPLAY_LOCALE, {
  timeZone: DISPLAY_TIME_ZONE,
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hourCycle: 'h23',
});

const timeFormatter = new Intl.DateTimeFormat(DISPLAY_LOCALE, {
  timeZone: DISPLAY_TIME_ZONE,
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

const dateFormatter = new Intl.DateTimeFormat(DISPLAY_LOCALE, {
  timeZone: DISPLAY_TIME_ZONE,
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
});

const longDateFormatter = new Intl.DateTimeFormat(DISPLAY_LOCALE, {
  timeZone: DISPLAY_TIME_ZONE,
  weekday: 'long',
  day: 'numeric',
  month: 'long',
});

export type LaPazFormat = 'date' | 'time' | 'datetime';

function toDate(value: string | Date | null | undefined): Date | null {
  if (value === null || value === undefined || value === '') {
    return null;
  }
  const date = value instanceof Date ? value : new Date(value);
  return Number.isNaN(date.getTime()) ? null : date;
}

export function formatTimeLaPaz(isoUtc: string): string {
  const date = toDate(isoUtc);
  return date ? timeWithSecondsFormatter.format(date) : '—';
}

export function formatLaPaz(
  value: string | Date | null | undefined,
  format: LaPazFormat = 'datetime',
): string {
  const date = toDate(value);
  if (!date) {
    return '—';
  }
  switch (format) {
    case 'date':
      return dateFormatter.format(date);
    case 'time':
      return timeFormatter.format(date);
    case 'datetime':
      return `${dateFormatter.format(date)} ${timeFormatter.format(date)}`;
  }
}

export function formatLongDateLaPaz(value: string | Date | null | undefined): string {
  const date = toDate(value);
  if (!date) {
    return '—';
  }
  const text = longDateFormatter.format(date).replace(',', '');
  return text.charAt(0).toUpperCase() + text.slice(1);
}
