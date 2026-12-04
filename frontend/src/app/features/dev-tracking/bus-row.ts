import { formatTimeLaPaz } from '../../shared/format/date-time';
import { BusMoved, Direction, Occupancy } from './tracking.models';

const DIRECTION_LABELS: Record<Direction, string> = { Outbound: 'Ida', Inbound: 'Vuelta' };
const OCCUPANCY_LABELS: Record<Occupancy, string> = {
  Empty: 'Vacío',
  Seats: 'Con asientos',
  Full: 'Lleno',
};
const NO_RECENT_OCCUPANCY = 'Sin dato reciente';
const speedFormatter = new Intl.NumberFormat('es-BO', { maximumFractionDigits: 1 });
const progressFormatter = new Intl.NumberFormat('es-BO', {
  style: 'percent',
  maximumFractionDigits: 0,
});
const MISSING = '—';

export interface BusRow {
  busId: string;
  internalNumber: string;
  plate: string;
  direction: string;
  lat: string;
  lng: string;
  speed: string;
  avgSpeed: string;
  progress: string;
  occupancy: string;
  heading: string;
  ageSeconds: number;
  recordedAt: string;
}

export function toBusRow(bus: BusMoved, nowMs: number): BusRow {
  return {
    busId: bus.busId,
    internalNumber: bus.internalNumber || MISSING,
    plate: bus.plate || MISSING,
    direction: DIRECTION_LABELS[bus.direction] ?? bus.direction,
    lat: bus.lat.toFixed(5),
    lng: bus.lng.toFixed(5),
    speed: formatSpeed(bus.speedKmh),
    avgSpeed: formatSpeed(bus.avgSpeedKmh),
    progress: formatProgress(bus.progressM, bus.routeLengthM),
    occupancy: (bus.occupancy && OCCUPANCY_LABELS[bus.occupancy]) || NO_RECENT_OCCUPANCY,
    heading: bus.heading == null ? MISSING : `${Math.round(bus.heading)}°`,
    ageSeconds: Math.max(0, Math.round((nowMs - Date.parse(bus.recordedAt)) / 1000)),
    recordedAt: formatTimeLaPaz(bus.recordedAt),
  };
}

function formatSpeed(speedKmh: number | null | undefined): string {
  return speedKmh == null ? MISSING : `${speedFormatter.format(speedKmh)} km/h`;
}

function formatProgress(
  progressM: number | null | undefined,
  routeLengthM: number | null | undefined,
): string {
  if (progressM == null || routeLengthM == null || routeLengthM <= 0) return MISSING;
  const ratio = Math.min(1, Math.max(0, progressM / routeLengthM));
  return progressFormatter.format(ratio);
}
