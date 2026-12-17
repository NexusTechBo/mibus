import { Direction } from '../../../api/models/direction';
import { RouteStatus } from '../../../api/models/route-status';
import { formatLaPaz } from '../../../shared/format/date-time';

export const ROUTE_STATUS_LABELS: Record<RouteStatus, string> = {
  Draft: 'Borrador',
  Published: 'Publicada',
  Archived: 'Archivada',
};

export const ROUTE_STATUS_CLASSES: Record<RouteStatus, string> = {
  Draft: 'bg-warning-bg text-warning',
  Published: 'bg-occupancy-empty-bg text-occupancy-empty',
  Archived: 'bg-divider text-muted',
};

export const DIRECTION_NAMES: Record<Direction, string> = {
  Outbound: 'ida',
  Inbound: 'vuelta',
};

export const DIRECTIONS: readonly Direction[] = ['Outbound', 'Inbound'];

export const ROUTE_PASSENGER_NOTICE =
  'La app del pasajero muestra el recorrido nuevo en hasta 5 min. Los buses que están en una vuelta de este sentido siguen con la versión anterior hasta que cambien de sentido.';

export function directionFromParam(value: string | null | undefined): Direction | null {
  switch (value) {
    case 'ida':
      return 'Outbound';
    case 'vuelta':
      return 'Inbound';
    default:
      return null;
  }
}

export function oppositeDirection(direction: Direction): Direction {
  return direction === 'Outbound' ? 'Inbound' : 'Outbound';
}

export function landmarkCountLabel(count: number): string {
  return count === 1 ? '1 punto de referencia' : `${count} puntos de referencia`;
}

export function publishedLabel(publishedAt: string | null, publishedByName: string | null): string {
  if (!publishedAt) {
    return '—';
  }
  const when = `Publicada el ${formatLaPaz(publishedAt)}`;
  return publishedByName ? `${when} por ${publishedByName}` : when;
}
