import { daysUntil } from '../../../shared/format/date-time';

export const LICENSE_WARNING_DAYS = 30;

export type LicenseState = 'valid' | 'expiring' | 'expired';

export interface LicenseStatus {
  state: LicenseState;
  label: string;
  chipClass: string;
}

export function licenseStatus(expiresOn: string, today: string): LicenseStatus {
  const days = daysUntil(expiresOn, today);
  if (days === null) {
    return { state: 'valid', label: '', chipClass: '' };
  }
  if (days < 0) {
    return { state: 'expired', label: 'Vencida', chipClass: 'bg-danger-bg text-danger' };
  }
  if (days <= LICENSE_WARNING_DAYS) {
    const label = days === 0 ? 'Vence hoy' : days === 1 ? 'Vence mañana' : `Vence en ${days} días`;
    return { state: 'expiring', label, chipClass: 'bg-warning-bg text-warning' };
  }
  return {
    state: 'valid',
    label: 'Vigente',
    chipClass: 'bg-occupancy-empty-bg text-occupancy-empty',
  };
}
