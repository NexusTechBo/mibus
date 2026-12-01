import { computed, DestroyRef, inject, Injectable, InjectionToken, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder } from '@microsoft/signalr';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { BusMoved, ConnectionStatus, Direction, DIRECTIONS, POC_LINE_ID } from './tracking.models';

/** Reintentos del receptor (ver "Reconexión del receptor" en `docs/02-arquitectura.md`). */
export const RECONNECT_DELAYS_MS = [0, 2000, 5000, 10000, 20000, 30000];
/** Una vez agotados los reintentos, se vuelve a intentar cada 30 s. */
const RESTART_DELAY_MS = 30000;

export type HubConnectionFactory = (url: string) => HubConnection;

/** Fábrica de conexiones al hub; se reemplaza en las pruebas por una conexión falsa. */
export const HUB_CONNECTION_FACTORY = new InjectionToken<HubConnectionFactory>(
  'HUB_CONNECTION_FACTORY',
  {
    providedIn: 'root',
    factory: () => (url) =>
      new HubConnectionBuilder().withUrl(url).withAutomaticReconnect(RECONNECT_DELAYS_MS).build(),
  },
);

/**
 * Suscripción a la línea 105 (ambos sentidos) del hub `/hubs/tracking`.
 * Se provee a nivel de componente: vive mientras la página esté abierta.
 */
@Injectable()
export class LiveTrackingService {
  private readonly connection = inject(HUB_CONNECTION_FACTORY)(
    `${inject(API_BASE_URL)}/hubs/tracking`,
  );
  private readonly busesById = signal<ReadonlyMap<string, BusMoved>>(new Map());
  private stopped = true;
  private hasConnectedBefore = false;
  private failedStarts = 0;
  private restartTimer: ReturnType<typeof setTimeout> | undefined;

  readonly lineId = POC_LINE_ID;
  readonly status = signal<ConnectionStatus>('disconnected');
  readonly reconnects = signal(0);
  readonly lastError = signal<string | null>(null);
  readonly buses = computed(() =>
    [...this.busesById().values()].sort((a, b) => a.busId.localeCompare(b.busId)),
  );

  constructor() {
    this.connection.on('BusMoved', (bus: BusMoved) => this.apply([bus]));
    this.connection.onreconnecting((error) => {
      this.status.set('reconnecting');
      this.lastError.set(error?.message ?? null);
    });
    this.connection.onreconnected(() => {
      this.reconnects.update((n) => n + 1);
      void this.onConnected();
    });
    this.connection.onclose((error) => {
      this.status.set('disconnected');
      if (error) this.lastError.set(error.message);
      // Reintentos automáticos agotados: seguir intentando mientras la página esté abierta.
      if (!this.stopped) this.scheduleStart(RESTART_DELAY_MS);
    });
    inject(DestroyRef).onDestroy(() => void this.stop());
  }

  async start(): Promise<void> {
    this.stopped = false;
    this.status.set('connecting');
    try {
      await this.connection.start();
    } catch (error) {
      this.status.set('disconnected');
      this.lastError.set(errorMessage(error));
      // `withAutomaticReconnect` no cubre el primer `start()`: se aplica la misma secuencia.
      this.scheduleStart(RECONNECT_DELAYS_MS[this.failedStarts++] ?? RESTART_DELAY_MS);
      return;
    }
    this.failedStarts = 0;
    if (this.hasConnectedBefore) this.reconnects.update((n) => n + 1);
    await this.onConnected();
  }

  async stop(): Promise<void> {
    this.stopped = true;
    clearTimeout(this.restartTimer);
    await this.connection.stop();
    this.status.set('disconnected');
  }

  /** Al conectar o reconectar: unirse a ambos sentidos y aplicar la foto actual. */
  private async onConnected(): Promise<void> {
    this.hasConnectedBefore = true;
    this.status.set('connected');
    this.lastError.set(null);
    try {
      const snapshots = await Promise.all(DIRECTIONS.map((direction) => this.join(direction)));
      this.apply(snapshots.flat());
    } catch (error) {
      this.lastError.set(errorMessage(error));
    }
  }

  private join(direction: Direction): Promise<BusMoved[]> {
    return this.connection.invoke<BusMoved[]>('JoinLine', this.lineId, direction);
  }

  /** Por bus gana la posición con el `recordedAt` más reciente. */
  private apply(updates: readonly BusMoved[]): void {
    if (updates.length === 0) return;
    this.busesById.update((current) => {
      let next: Map<string, BusMoved> | undefined;
      for (const bus of updates) {
        const known = (next ?? current).get(bus.busId);
        if (known && Date.parse(known.recordedAt) >= Date.parse(bus.recordedAt)) continue;
        next ??= new Map(current);
        next.set(bus.busId, bus);
      }
      return next ?? current;
    });
  }

  private scheduleStart(delayMs: number): void {
    clearTimeout(this.restartTimer);
    this.restartTimer = setTimeout(() => {
      if (!this.stopped) void this.start();
    }, delayMs);
  }
}

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
