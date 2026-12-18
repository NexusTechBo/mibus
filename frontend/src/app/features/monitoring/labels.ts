import { Direction } from '../../api/models/direction';
import { OccupancyLevel } from '../../api/models/occupancy-level';
import { BusStatus } from './live-indicators';
import { MarkerStatus } from './monitoring-map';

export const DIRECTION_LABELS: Record<Direction, string> = { Outbound: 'Ida', Inbound: 'Vuelta' };

export const STATUS_LABELS: Record<BusStatus, string> = {
  onRoute: 'En ruta',
  offRoute: 'Fuera de ruta',
  stale: 'Sin actualizar',
};

export const OCCUPANCY_LABELS: Record<OccupancyLevel, string> = {
  Empty: 'Vacío',
  Seats: 'Con asientos',
  Full: 'Lleno',
};

export const OCCUPANCY_CLASSES: Record<OccupancyLevel, string> = {
  Empty: 'bg-occupancy-empty-bg text-occupancy-empty',
  Seats: 'bg-occupancy-seats-bg text-occupancy-seats',
  Full: 'bg-occupancy-full-bg text-occupancy-full',
};

export const STATUS_CHIP_CLASSES: Record<MarkerStatus, string> = {
  onRoute: 'bg-bus text-bus-ink',
  offRoute: 'bg-occupancy-full-accent text-white',
  stale: 'bg-[#8A9590] text-white',
  alert: 'bg-danger text-white',
};

export const ALERT_STATUS_LABEL = 'Con alerta';

export function busLabel(internalNumber: string | null): string {
  return internalNumber ? `Int. ${internalNumber}` : 'Bus sin interno';
}
