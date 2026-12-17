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

const BS_INPUT_PATTERN = /^(\d{1,7})(?:[.,](\d{1,2}))?$/;

export function parseBs(text: string): number | null {
  const compact = text
    .trim()
    .replace(/^bs\.?\s*/i, '')
    .trim();
  const match = BS_INPUT_PATTERN.exec(compact);
  if (!match) {
    return null;
  }
  return Number(match[1]) * 100 + Number((match[2] ?? '').padEnd(2, '0'));
}

export function formatBsAmount(cents: number | null | undefined): string {
  if (cents === null || cents === undefined || !Number.isFinite(cents)) {
    return '';
  }
  return bolivianoFormatter.format(Math.trunc(cents) / 100);
}
