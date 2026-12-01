export const DISPLAY_TIME_ZONE = 'America/La_Paz';

const timeFormatter = new Intl.DateTimeFormat('es-BO', {
  timeZone: DISPLAY_TIME_ZONE,
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hour12: false,
});

export function formatTimeLaPaz(isoUtc: string): string {
  const date = new Date(isoUtc);
  return Number.isNaN(date.getTime()) ? '—' : timeFormatter.format(date);
}
