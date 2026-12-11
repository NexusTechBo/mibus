import { computed, DestroyRef, inject, Injectable, InjectionToken, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder } from '@microsoft/signalr';
import { API_BASE_URL } from '../../core/config/api-base-url';
import {
  BusMoved,
  BusRemoved,
  ConnectionStatus,
  Direction,
  DIRECTIONS,
  LineBusMoved,
  POC_LINE_ID,
} from './tracking.models';

export const RECONNECT_DELAYS_MS = [0, 2000, 5000, 10000, 20000, 30000];
const RESTART_DELAY_MS = 30000;
const LINE_NOT_FOUND = 'line-not-found:';
const LINE_NOT_FOUND_MESSAGE = 'La línea no existe o no está disponible.';

export type HubConnectionFactory = (url: string) => HubConnection;

export const HUB_CONNECTION_FACTORY = new InjectionToken<HubConnectionFactory>(
  'HUB_CONNECTION_FACTORY',
  {
    providedIn: 'root',
    factory: () => (url) =>
      new HubConnectionBuilder().withUrl(url).withAutomaticReconnect(RECONNECT_DELAYS_MS).build(),
  },
);

@Injectable()
export class LiveTrackingService {
  private readonly connection = inject(HUB_CONNECTION_FACTORY)(
    `${inject(API_BASE_URL)}/hubs/tracking`,
  );
  private readonly busesById = signal<ReadonlyMap<string, BusMoved>>(new Map());
  private readonly routeDirections = new Map<string, Direction>();
  private refreshing = false;
  private stopped = true;
  private hasConnectedBefore = false;
  private failedStarts = 0;
  private restartTimer: ReturnType<typeof setTimeout> | undefined;

  readonly lineId = POC_LINE_ID;
  readonly status = signal<ConnectionStatus>('disconnected');
  readonly reconnects = signal(0);
  readonly lastError = signal<string | null>(null);
  readonly lineNotFound = signal(false);
  readonly buses = computed(() =>
    [...this.busesById().values()].sort((a, b) => a.busId.localeCompare(b.busId)),
  );

  constructor() {
    this.connection.on('LineBusMoved', (bus: LineBusMoved) => this.applyLine(bus));
    this.connection.on('BusRemoved', (removed: BusRemoved) => this.remove(removed));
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

  private async onConnected(): Promise<void> {
    this.hasConnectedBefore = true;
    this.status.set('connected');
    this.lastError.set(null);
    const results = await Promise.allSettled(DIRECTIONS.map((direction) => this.join(direction)));
    const snapshot = results.flatMap((result) =>
      result.status === 'fulfilled' ? result.value : [],
    );
    const failure = results.find(
      (result): result is PromiseRejectedResult => result.status === 'rejected',
    );
    const notFound = failure !== undefined && isLineNotFound(failure.reason);
    this.lineNotFound.set(notFound);
    if (failure) {
      this.lastError.set(notFound ? LINE_NOT_FOUND_MESSAGE : errorMessage(failure.reason));
      this.apply(snapshot);
      return;
    }
    this.replace(snapshot);
  }

  private join(direction: Direction): Promise<BusMoved[]> {
    return this.connection.invoke<BusMoved[]>('JoinLine', this.lineId, direction);
  }

  private applyLine(update: LineBusMoved): void {
    const known = this.busesById().get(update.busId);
    const sameRoute = known !== undefined && (update.routeId ?? null) === (known.routeId ?? null);
    const direction =
      (update.routeId ? this.routeDirections.get(update.routeId) : undefined) ??
      (sameRoute ? known.direction : undefined);
    if (!direction) {
      void this.refreshSnapshot();
      return;
    }
    this.apply([
      {
        ...update,
        lineId: this.lineId,
        direction,
        plate: known?.plate,
        routeLengthM: sameRoute ? known.routeLengthM : undefined,
      },
    ]);
  }

  private async refreshSnapshot(): Promise<void> {
    if (this.refreshing) return;
    this.refreshing = true;
    try {
      const results = await Promise.allSettled(DIRECTIONS.map((direction) => this.join(direction)));
      this.apply(results.flatMap((result) => (result.status === 'fulfilled' ? result.value : [])));
    } finally {
      this.refreshing = false;
    }
  }

  private apply(updates: readonly BusMoved[]): void {
    if (updates.length === 0) return;
    this.learnRoutes(updates);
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

  private learnRoutes(buses: readonly BusMoved[]): void {
    for (const bus of buses) {
      if (bus.routeId) this.routeDirections.set(bus.routeId, bus.direction);
    }
  }

  private replace(snapshot: readonly BusMoved[]): void {
    this.learnRoutes(snapshot);
    this.busesById.update((current) => {
      const next = new Map<string, BusMoved>();
      for (const bus of snapshot) {
        const known = current.get(bus.busId);
        next.set(
          bus.busId,
          known && Date.parse(known.recordedAt) > Date.parse(bus.recordedAt) ? known : bus,
        );
      }
      return next;
    });
  }

  private remove(removed: BusRemoved): void {
    this.busesById.update((current) => {
      const known = current.get(removed.busId);
      if (!known || known.lineId !== removed.lineId || known.direction !== removed.direction) {
        return current;
      }
      const next = new Map(current);
      next.delete(removed.busId);
      return next;
    });
  }

  private scheduleStart(delayMs: number): void {
    clearTimeout(this.restartTimer);
    this.restartTimer = setTimeout(() => {
      if (!this.stopped) void this.start();
    }, delayMs);
  }
}

function isLineNotFound(error: unknown): boolean {
  return errorMessage(error).includes(LINE_NOT_FOUND);
}

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
