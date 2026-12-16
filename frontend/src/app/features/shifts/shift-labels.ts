import { ShiftStatus } from '../../api/models/shift-status';

export const SHIFT_STATUS_LABELS: Record<ShiftStatus, string> = {
  Active: 'En curso',
  Ended: 'Terminado',
  ForceClosed: 'Cerrado por la central',
  AutoClosed: 'Cerrado automáticamente',
  Replaced: 'Relevado',
};

export const SHIFT_STATUS_CLASSES: Record<ShiftStatus, string> = {
  Active: 'bg-occupancy-empty-bg text-occupancy-empty',
  Ended: 'bg-divider text-label',
  ForceClosed: 'bg-danger-bg text-danger',
  AutoClosed: 'bg-warning-bg text-warning',
  Replaced: 'bg-divider text-label',
};

export const SHIFT_STATUS_OPTIONS: readonly { value: 'all' | ShiftStatus; label: string }[] = [
  { value: 'all', label: 'Todos' },
  { value: 'Active', label: 'En curso' },
  { value: 'Ended', label: 'Terminados' },
  { value: 'ForceClosed', label: 'Cerrados por la central' },
  { value: 'AutoClosed', label: 'Cerrados automáticamente' },
  { value: 'Replaced', label: 'Relevados' },
];

export const SHIFT_PAGE_SIZE = 20;
