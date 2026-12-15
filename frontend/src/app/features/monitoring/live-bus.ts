import { AdminLiveBusResponse } from '../../api/models/admin-live-bus-response';
import { Direction } from '../../api/models/direction';
import { OccupancyLevel } from '../../api/models/occupancy-level';

export const DIRECTIONS: readonly Direction[] = ['Outbound', 'Inbound'];
export const MAX_ON_ROUTE_M = 300;

export interface BusMoved {
  busId: string;
  lineId: string;
  direction: Direction;
  lat: number;
  lng: number;
  speedKmh?: number | null;
  heading?: number | null;
  recordedAt: string;
  internalNumber?: string | null;
  plate?: string | null;
  progressM?: number | null;
  routeLengthM?: number | null;
  avgSpeedKmh?: number | null;
  occupancy?: OccupancyLevel | null;
  routeId?: string | null;
}

export type BusRemovedReason = 'DirectionChanged' | 'ShiftEnded';

export interface BusRemoved {
  busId: string;
  lineId: string;
  direction: Direction;
  reason: BusRemovedReason;
}

export interface LiveBus {
  busId: string;
  lineId: string;
  direction: Direction;
  lat: number;
  lng: number;
  speedKmh: number | null;
  heading: number | null;
  recordedAt: string;
  recordedAtMs: number;
  internalNumber: string | null;
  plate: string | null;
  progressM: number | null;
  routeLengthM: number | null;
  avgSpeedKmh: number | null;
  occupancy: OccupancyLevel | null;
  offRoute: boolean;
  offRouteM: number | null;
  shiftId: string | null;
  tripSequence: number | null;
  driverName: string | null;
  updatedAt: number;
}

export function fromSnapshot(item: AdminLiveBusResponse, updatedAt: number): LiveBus {
  const offRoute = item.offRouteM !== null && item.offRouteM > MAX_ON_ROUTE_M;
  return {
    busId: item.busId,
    lineId: item.lineId,
    direction: item.direction,
    lat: item.lat,
    lng: item.lng,
    speedKmh: item.speedKmh,
    heading: item.heading,
    recordedAt: item.recordedAt,
    recordedAtMs: Date.parse(item.recordedAt),
    internalNumber: item.internalNumber,
    plate: item.plate,
    progressM: offRoute ? null : item.progressM,
    routeLengthM: item.routeLengthM,
    avgSpeedKmh: item.avgSpeedKmh,
    occupancy: item.occupancy,
    offRoute,
    offRouteM: item.offRouteM,
    shiftId: item.shiftId,
    tripSequence: item.tripSequence,
    driverName: item.driver.fullName,
    updatedAt,
  };
}

export function fromBusMoved(event: BusMoved, known: LiveBus | null, updatedAt: number): LiveBus {
  const progressM = event.progressM ?? null;
  const routeLengthM = event.routeLengthM ?? null;
  const offRoute = progressM === null && routeLengthM !== null;
  const sameTrip = known !== null && known.direction === event.direction;
  return {
    busId: event.busId,
    lineId: event.lineId,
    direction: event.direction,
    lat: event.lat,
    lng: event.lng,
    speedKmh: event.speedKmh ?? null,
    heading: event.heading ?? null,
    recordedAt: event.recordedAt,
    recordedAtMs: Date.parse(event.recordedAt),
    internalNumber: event.internalNumber ?? known?.internalNumber ?? null,
    plate: event.plate ?? known?.plate ?? null,
    progressM,
    routeLengthM,
    avgSpeedKmh: event.avgSpeedKmh ?? null,
    occupancy: event.occupancy ?? null,
    offRoute,
    offRouteM: offRoute ? (known?.offRoute ? known.offRouteM : null) : null,
    shiftId: known?.shiftId ?? null,
    tripSequence: nextTripSequence(known, sameTrip),
    driverName: known?.driverName ?? null,
    updatedAt,
  };
}

function nextTripSequence(known: LiveBus | null, sameTrip: boolean): number | null {
  if (known === null || known.tripSequence === null) {
    return null;
  }
  return sameTrip ? known.tripSequence : known.tripSequence + 1;
}
