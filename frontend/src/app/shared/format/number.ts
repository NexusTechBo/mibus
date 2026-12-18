const integerFormatter = new Intl.NumberFormat('es-BO', { maximumFractionDigits: 0 });
const decimalFormatter = new Intl.NumberFormat('es-BO', {
  minimumFractionDigits: 1,
  maximumFractionDigits: 1,
});

export function formatCount(value: number): string {
  return integerFormatter.format(value);
}

export function formatDecimal(value: number): string {
  return decimalFormatter.format(value);
}
