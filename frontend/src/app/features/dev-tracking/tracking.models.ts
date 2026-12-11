export type Direction = 'Outbound' | 'Inbound';

export const DIRECTIONS: readonly Direction[] = ['Outbound', 'Inbound'];

export type Occupancy = 'Empty' | 'Seats' | 'Full';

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
  occupancy?: Occupancy | null;
  routeId?: string | null;
}

export interface LineBusMoved {
  busId: string;
  lat: number;
  lng: number;
  speedKmh?: number | null;
  heading?: number | null;
  recordedAt: string;
  internalNumber?: string | null;
  progressM?: number | null;
  avgSpeedKmh?: number | null;
  occupancy?: Occupancy | null;
  routeId?: string | null;
}

export type BusRemovedReason = 'DirectionChanged' | 'ShiftEnded';

export interface BusRemoved {
  busId: string;
  lineId: string;
  direction: Direction;
  reason: BusRemovedReason;
}

export type ConnectionStatus = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

export const POC_LINE_ID = '00000000-0000-0000-0000-000000000105';
