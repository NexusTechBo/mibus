export type Direction = 'Outbound' | 'Inbound';

export const DIRECTIONS: readonly Direction[] = ['Outbound', 'Inbound'];

export interface BusMoved {
  busId: string;
  lineId: string;
  direction: Direction;
  lat: number;
  lng: number;
  speedKmh: number | null;
  heading: number | null;
  recordedAt: string;
}

export type ConnectionStatus = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

export const POC_LINE_ID = '00000000-0000-0000-0000-000000000105';
