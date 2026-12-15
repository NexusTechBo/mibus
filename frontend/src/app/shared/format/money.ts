const bolivianoFormatter = new Intl.NumberFormat('es-BO', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

export function formatBs(cents: number | null | undefined): string {
  if (cents === null || cents === undefined || !Number.isFinite(cents)) {
    return '—';
  }
  const sign = cents < 0 ? '-' : '';
  return `${sign}Bs ${bolivianoFormatter.format(Math.abs(Math.trunc(cents)) / 100)}`;
}
