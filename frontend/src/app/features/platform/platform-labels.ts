import { TenantStatus } from '../../api/models/tenant-status';

export const TENANT_STATUS_LABELS: Record<TenantStatus, string> = {
  Active: 'Activa',
  Suspended: 'Suspendida',
};

export const TENANT_STATUS_CLASSES: Record<TenantStatus, string> = {
  Active: 'bg-occupancy-empty-bg text-occupancy-empty',
  Suspended: 'bg-danger-bg text-danger',
};
