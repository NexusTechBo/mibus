/** Vista genérica de la respuesta de `GET /poc/stats`, cuya forma aún puede cambiar. */
export type StatsView =
  { kind: 'table'; columns: string[]; rows: string[][] } | { kind: 'raw'; text: string };

type JsonObject = Record<string, unknown>;

const isObject = (value: unknown): value is JsonObject =>
  typeof value === 'object' && value !== null && !Array.isArray(value);

/**
 * Lista de objetos → una fila por objeto. Objeto de objetos (p. ej. por dispositivo) → una fila
 * por clave. Cualquier otra forma se muestra como JSON.
 */
export function toStatsView(data: unknown): StatsView {
  if (Array.isArray(data) && data.length > 0 && data.every(isObject)) {
    return buildTable(data.map((item) => [undefined, item] as const));
  }
  if (isObject(data)) {
    const entries = Object.entries(data);
    if (entries.length > 0 && entries.every(([, value]) => isObject(value))) {
      return buildTable(entries as [string, JsonObject][]);
    }
  }
  return { kind: 'raw', text: JSON.stringify(data, null, 2) ?? '' };
}

function buildTable(entries: readonly (readonly [string | undefined, JsonObject])[]): StatsView {
  const keyed = entries.some(([key]) => key !== undefined);
  const columns = [...new Set(entries.flatMap(([, item]) => Object.keys(item)))];
  const rows = entries.map(([key, item]) => [
    ...(keyed ? [key ?? ''] : []),
    ...columns.map((column) => formatCell(item[column])),
  ]);
  return { kind: 'table', columns: keyed ? ['clave', ...columns] : columns, rows };
}

function formatCell(value: unknown): string {
  if (value === undefined || value === null) return '—';
  if (typeof value === 'number') return Number.isInteger(value) ? String(value) : value.toFixed(2);
  if (typeof value === 'object') return JSON.stringify(value);
  return String(value);
}
