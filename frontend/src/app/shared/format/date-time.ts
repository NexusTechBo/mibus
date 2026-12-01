/** Zona horaria en la que el panel muestra todas las fechas (el backend las envía en UTC). */
export const DISPLAY_TIME_ZONE = 'America/La_Paz';

const timeFormatter = new Intl.DateTimeFormat('es-BO', {
  timeZone: DISPLAY_TIME_ZONE,
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hour12: false,
});

/** Hora (HH:mm:ss) de una fecha ISO-8601 UTC, en la zona horaria de Bolivia. */
export function formatTimeLaPaz(isoUtc: string): string {
  const date = new Date(isoUtc);
  return Number.isNaN(date.getTime()) ? '—' : timeFormatter.format(date);
}
