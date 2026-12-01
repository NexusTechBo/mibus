/**
 * Contratos de la PoC de tiempo real (Hito 1), ver `docs/02-arquitectura.md`.
 * Los eventos de SignalR no salen en el OpenAPI, por eso se tipan a mano aquí y no en `src/app/api/`.
 */
export type Direction = 'Outbound' | 'Inbound';

export const DIRECTIONS: readonly Direction[] = ['Outbound', 'Inbound'];

/** Evento `BusMoved` del hub `/hubs/tracking` (solo datos públicos). */
export interface BusMoved {
  busId: string;
  lineId: string;
  direction: Direction;
  lat: number;
  lng: number;
  /** `null` si el GPS no la reporta. */
  speedKmh: number | null;
  /** Grados (0 = norte); `null` si el GPS no lo reporta. */
  heading: number | null;
  /** ISO-8601 UTC. */
  recordedAt: string;
}

export type ConnectionStatus = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

/** Línea 105 de los datos ficticios de la PoC. */
export const POC_LINE_ID = '00000000-0000-0000-0000-000000000105';
