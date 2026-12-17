import { FareTableState } from '../../api/models/fare-table-state';
import { PassengerCategory } from '../../api/models/passenger-category';
import { formatLaPaz } from '../../shared/format/date-time';
import { SelectOption } from '../../shared/ui/select-field';

export const FARE_STATE_LABELS: Record<FareTableState, string> = {
  Draft: 'Borrador',
  Current: 'Vigente',
  Scheduled: 'Programada',
  Superseded: 'Reemplazada',
  Archived: 'Retirada',
};

export const FARE_STATE_CLASSES: Record<FareTableState, string> = {
  Draft: 'bg-warning-bg text-warning',
  Current: 'bg-occupancy-empty-bg text-occupancy-empty',
  Scheduled: 'bg-primary-soft text-primary-dark',
  Superseded: 'bg-divider text-label',
  Archived: 'bg-divider text-muted',
};

export const CATEGORY_LABELS: Record<PassengerCategory, string> = {
  General: 'General',
  Student: 'Estudiante',
  Senior: 'Adulto mayor',
};

export const CATEGORY_SHORT_LABELS: Record<PassengerCategory, string> = {
  General: 'General',
  Student: 'Estud.',
  Senior: 'Adulto m.',
};

export const CATEGORY_REQUIREMENTS: Record<PassengerCategory, string> = {
  General: '—',
  Student: 'Carnet estudiantil',
  Senior: 'Carnet de identidad',
};

export const CALCULATION_OPTIONS: readonly SelectOption[] = [
  { value: 'FixedAmount', label: 'Monto fijo por tramo' },
  { value: 'DiscountPercent', label: 'Descuento %' },
];

export const CARD_HOLDERS_NOTICE = 'Estudiantes y adultos mayores muestran su carnet al chofer.';

export const PASSENGER_DELAY_NOTICE =
  'El pasajero verá los cambios en hasta 5 min desde que la tarifa rija.';

export function validityLabel(
  effectiveFrom: string | null | undefined,
  effectiveUntil: string | null | undefined,
): string {
  if (!effectiveFrom) {
    return 'Rige al publicar';
  }
  const from = `Desde el ${formatLaPaz(effectiveFrom)}`;
  return effectiveUntil ? `${from} hasta el ${formatLaPaz(effectiveUntil)}` : from;
}

export function segmentCountLabel(count: number): string {
  return count === 1 ? '1 tramo' : `${count} tramos`;
}
