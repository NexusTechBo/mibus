import { Direction } from '../../api/models/direction';
import { LiveBus } from './live-bus';

export type BusStatus = 'onRoute' | 'offRoute' | 'stale';

export const MOVING_SPEED_KMH = 5;
export const STALE_MOVING_MS = 25_000;
export const STALE_STOPPED_MS = 45_000;
export const DROP_AFTER_MS = 10 * 60_000;
export const MIN_SPEED_KMH = 10;
export const MAX_SPEED_KMH = 60;
export const MIN_BUSES_FOR_HEADWAY = 3;
export const BUNCHING_MIN_SECONDS = 60;
export const BUNCHING_HEADWAY_RATIO = 0.25;
export const GAP_HEADWAY_RATIO = 2;
export const GAP_MIN_EXTRA_SECONDS = 5 * 60;

export function busAgeMs(bus: Pick<LiveBus, 'recordedAtMs'>, nowMs: number, clockOffsetMs: number) {
  return Math.max(0, nowMs + clockOffsetMs - bus.recordedAtMs);
}

export function isStale(
  bus: Pick<LiveBus, 'recordedAtMs' | 'speedKmh'>,
  nowMs: number,
  clockOffsetMs: number,
): boolean {
  const moving = (bus.speedKmh ?? 0) >= MOVING_SPEED_KMH;
  return busAgeMs(bus, nowMs, clockOffsetMs) > (moving ? STALE_MOVING_MS : STALE_STOPPED_MS);
}

export function busStatus(
  bus: Pick<LiveBus, 'recordedAtMs' | 'speedKmh' | 'offRoute'>,
  nowMs: number,
  clockOffsetMs: number,
): BusStatus {
  if (isStale(bus, nowMs, clockOffsetMs)) {
    return 'stale';
  }
  return bus.offRoute ? 'offRoute' : 'onRoute';
}

export function speedForGapKmh(bus: Pick<LiveBus, 'avgSpeedKmh' | 'speedKmh'>): number {
  return Math.min(MAX_SPEED_KMH, Math.max(MIN_SPEED_KMH, bus.avgSpeedKmh ?? bus.speedKmh ?? 0));
}

export interface BusGap {
  behind: LiveBus;
  ahead: LiveBus;
  gapM: number;
  gapSeconds: number;
}

export interface DirectionSpacing {
  direction: Direction;
  busCount: number;
  headwaySeconds: number | null;
  bunched: BusGap[];
  longGaps: BusGap[];
}

export function gapsAlongRoute(buses: readonly LiveBus[]): BusGap[] {
  const ordered = buses
    .filter((bus): bus is LiveBus & { progressM: number } => bus.progressM !== null)
    .sort((a, b) => a.progressM - b.progressM);
  const gaps: BusGap[] = [];
  for (let i = 0; i + 1 < ordered.length; i++) {
    const behind = ordered[i];
    const ahead = ordered[i + 1];
    const gapM = ahead.progressM - behind.progressM;
    gaps.push({ behind, ahead, gapM, gapSeconds: gapM / (speedForGapKmh(behind) / 3.6) });
  }
  return gaps;
}

export function median(values: readonly number[]): number | null {
  if (values.length === 0) {
    return null;
  }
  const sorted = [...values].sort((a, b) => a - b);
  const middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
}

export function directionSpacing(
  direction: Direction,
  buses: readonly LiveBus[],
  isUsable: (bus: LiveBus) => boolean,
): DirectionSpacing {
  const usable = buses.filter(
    (bus) => bus.direction === direction && bus.progressM !== null && isUsable(bus),
  );
  const empty = { direction, busCount: usable.length, bunched: [], longGaps: [] };
  if (usable.length < MIN_BUSES_FOR_HEADWAY) {
    return { ...empty, headwaySeconds: null };
  }
  const gaps = gapsAlongRoute(usable);
  const headway = median(gaps.map((gap) => gap.gapSeconds));
  if (headway === null) {
    return { ...empty, headwaySeconds: null };
  }
  const bunchLimit = Math.max(BUNCHING_MIN_SECONDS, headway * BUNCHING_HEADWAY_RATIO);
  const gapLimit = Math.max(headway * GAP_HEADWAY_RATIO, headway + GAP_MIN_EXTRA_SECONDS);
  return {
    direction,
    busCount: usable.length,
    headwaySeconds: Math.round(headway),
    bunched: gaps.filter((gap) => gap.gapSeconds <= bunchLimit),
    longGaps: gaps.filter((gap) => gap.gapSeconds >= gapLimit),
  };
}

export function formatHeadway(seconds: number | null): string {
  if (seconds === null) {
    return '—';
  }
  return `cada ~${Math.max(1, Math.round(seconds / 60))} min`;
}

export function formatMinutes(seconds: number): string {
  return `${Math.max(1, Math.round(seconds / 60))} min`;
}

export function formatDistance(meters: number): string {
  if (meters < 1000) {
    return `${Math.round(meters)} m`;
  }
  return `${(meters / 1000).toLocaleString('es-BO', { maximumFractionDigits: 1 })} km`;
}

export function formatAgo(ms: number): string {
  const seconds = Math.max(0, Math.round(ms / 1000));
  if (seconds < 60) {
    return `hace ${seconds} s`;
  }
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) {
    return `hace ${minutes} min`;
  }
  return `hace ${Math.floor(minutes / 60)} h ${minutes % 60} min`;
}
