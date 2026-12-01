import { formatTimeLaPaz } from '../../shared/format/date-time';
import { BusMoved, Direction } from './tracking.models';

const DIRECTION_LABELS: Record<Direction, string> = { Outbound: 'Ida', Inbound: 'Vuelta' };
const speedFormatter = new Intl.NumberFormat('es-BO', { maximumFractionDigits: 1 });
const MISSING = '—';

export interface BusRow {
  busId: string;
  direction: string;
  lat: string;
  lng: string;
  speed: string;
  heading: string;
  ageSeconds: number;
  recordedAt: string;
}

/** Fila de la tabla de `/dev/tracking`. Velocidad y rumbo nulos se muestran como "—", nunca como 0. */
export function toBusRow(bus: BusMoved, nowMs: number): BusRow {
  return {
    busId: bus.busId,
    direction: DIRECTION_LABELS[bus.direction] ?? bus.direction,
    lat: bus.lat.toFixed(5),
    lng: bus.lng.toFixed(5),
    speed: bus.speedKmh == null ? MISSING : `${speedFormatter.format(bus.speedKmh)} km/h`,
    heading: bus.heading == null ? MISSING : `${Math.round(bus.heading)}°`,
    ageSeconds: Math.max(0, Math.round((nowMs - Date.parse(bus.recordedAt)) / 1000)),
    recordedAt: formatTimeLaPaz(bus.recordedAt),
  };
}
