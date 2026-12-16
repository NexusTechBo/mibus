import { BusStatus } from '../../api/models/bus-status';
import { DriverStatus } from '../../api/models/driver-status';
import { VehicleType } from '../../api/models/vehicle-type';
import { SelectOption } from '../../shared/ui/select-field';

export const BUS_STATUS_LABELS: Record<BusStatus, string> = {
  Active: 'Activo',
  Workshop: 'En taller',
  Retired: 'De baja',
};

export const BUS_STATUS_CLASSES: Record<BusStatus, string> = {
  Active: 'bg-occupancy-empty-bg text-occupancy-empty',
  Workshop: 'bg-warning-bg text-warning',
  Retired: 'bg-divider text-label',
};

export const VEHICLE_TYPE_LABELS: Record<VehicleType, string> = {
  Micro: 'Micro',
  Minibus: 'Minibús',
  Trufi: 'Trufi',
};

export const VEHICLE_TYPE_OPTIONS: readonly SelectOption[] = (
  Object.keys(VEHICLE_TYPE_LABELS) as VehicleType[]
).map((value) => ({ value, label: VEHICLE_TYPE_LABELS[value] }));

export const DRIVER_STATUS_LABELS: Record<DriverStatus, string> = {
  Active: 'Activo',
  Suspended: 'Suspendido',
};

export const DRIVER_STATUS_CLASSES: Record<DriverStatus, string> = {
  Active: 'bg-occupancy-empty-bg text-occupancy-empty',
  Suspended: 'bg-danger-bg text-danger',
};

export const PAGE_SIZE = 20;
