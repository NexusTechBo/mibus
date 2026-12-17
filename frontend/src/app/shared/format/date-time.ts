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

const LA_PAZ_UTC_OFFSET_HOURS = 4;
const DAY_MS = 24 * 60 * 60 * 1000;
const DATE_ONLY_PATTERN = /^(\d{4})-(\d{2})-(\d{2})$/;

const isoDayFormatter = new Intl.DateTimeFormat('en-CA', {
  timeZone: DISPLAY_TIME_ZONE,
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
});

function parseDateOnly(value: string): number | null {
  const match = DATE_ONLY_PATTERN.exec(value);
  if (!match) {
    return null;
  }
  const utc = Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
  return Number.isNaN(utc) ? null : utc;
}

export function laPazToday(nowMs: number = Date.now()): string {
  return isoDayFormatter.format(new Date(nowMs));
}

export function addDays(date: string, days: number): string | null {
  const utc = parseDateOnly(date);
  return utc === null ? null : new Date(utc + days * DAY_MS).toISOString().slice(0, 10);
}

export function daysUntil(date: string, today: string): number | null {
  const target = parseDateOnly(date);
  const base = parseDateOnly(today);
  return target === null || base === null ? null : Math.round((target - base) / DAY_MS);
}

export function laPazDayStartIso(date: string): string | null {
  const utc = parseDateOnly(date);
  return utc === null
    ? null
    : new Date(utc + LA_PAZ_UTC_OFFSET_HOURS * 60 * 60 * 1000).toISOString();
}

export function formatDateOnly(value: string | null | undefined): string {
  const match = value ? DATE_ONLY_PATTERN.exec(value) : null;
  return match ? `${match[3]}/${match[2]}/${match[1]}` : '—';
}

export function formatDuration(fromIso: string, toIso: string | null, nowMs = Date.now()): string {
  const from = toDate(fromIso);
  const to = toIso ? toDate(toIso) : new Date(nowMs);
  if (!from || !to) {
    return '—';
  }
  const minutes = Math.max(0, Math.round((to.getTime() - from.getTime()) / 60000));
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  return hours > 0 ? `${hours} h ${rest} min` : `${rest} min`;
}

const LOCAL_TIME_PATTERN = /^(\d{2}):(\d{2})$/;

export interface LaPazLocal {
  date: string;
  time: string;
}

export function laPazLocalToIso(date: string, time = '00:00'): string | null {
  const day = DATE_ONLY_PATTERN.exec(date);
  const clock = LOCAL_TIME_PATTERN.exec(time);
  if (!day || !clock) {
    return null;
  }
  const [year, month, dayOfMonth] = [Number(day[1]), Number(day[2]), Number(day[3])];
  const [hours, minutes] = [Number(clock[1]), Number(clock[2])];
  if (hours > 23 || minutes > 59) {
    return null;
  }
  const local = new Date(Date.UTC(year, month - 1, dayOfMonth, hours, minutes));
  if (
    local.getUTCFullYear() !== year ||
    local.getUTCMonth() !== month - 1 ||
    local.getUTCDate() !== dayOfMonth
  ) {
    return null;
  }
  return new Date(local.getTime() + LA_PAZ_UTC_OFFSET_HOURS * 60 * 60 * 1000).toISOString();
}

export function isoToLaPazLocal(value: string | null | undefined): LaPazLocal | null {
  const date = toDate(value);
  if (!date) {
    return null;
  }
  const local = new Date(date.getTime() - LA_PAZ_UTC_OFFSET_HOURS * 60 * 60 * 1000).toISOString();
  return { date: local.slice(0, 10), time: local.slice(11, 16) };
}
