import { computed, DestroyRef, inject, Injectable, InjectionToken, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
import { Subscription } from 'rxjs';
import { AdminLiveBusResponse } from '../../api/models/admin-live-bus-response';
import { LiveService } from '../../api/services/live.service';
import { SessionStore } from '../../core/auth/session.store';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { readProblem } from '../../shared/forms/problem-details';
import { BusMoved, BusRemoved, fromBusMoved, fromSnapshot, LiveBus } from './live-bus';
import { busAgeMs, DROP_AFTER_MS } from './live-indicators';

export const RECONNECT_DELAYS_MS = [0, 2_000, 5_000, 10_000, 20_000, 30_000];
export const RESTART_DELAYS_MS = [2_000, 5_000, 10_000, 20_000, 30_000];
export const SNAPSHOT_RETRY_DELAYS_MS = [5_000, 10_000, 20_000, 30_000];
export const DEFAULT_RETRY_AFTER_SECONDS = 5;
export const UNKNOWN_BUS_DEBOUNCE_MS = 2_000;
export const UNKNOWN_BUS_COOLDOWN_MS = 30_000;
export const TICK_MS = 5_000;
export const REMOVED_MEMORY_MS = 60_000;
export const LINE_NOT_FOUND_PREFIX = 'line-not-found: ';

export type HubFactory = (url: string) => HubConnection;

export const LIVE_HUB_FACTORY = new InjectionToken<HubFactory>('LIVE_HUB_FACTORY', {
  providedIn: 'root',
  factory: () => (url) =>
    new HubConnectionBuilder()
      .withUrl(url, { withCredentials: true })
      .withAutomaticReconnect(RECONNECT_DELAYS_MS)
      .build(),
});

export type HubStatus = 'idle' | 'connecting' | 'connected' | 'reconnecting' | 'disconnected';
export type SnapshotStatus = 'idle' | 'loading' | 'ready' | 'unavailable' | 'error';

@Injectable()
export class TenantLiveService {
  private readonly live = inject(LiveService);
  private readonly createHub = inject(LIVE_HUB_FACTORY);
  private readonly hubUrl = `${inject(API_BASE_URL)}/hubs/tracking`;
  private readonly session = inject(SessionStore);

  private readonly busesById = signal<ReadonlyMap<string, LiveBus>>(new Map());
  private readonly parkedById = signal<ReadonlyMap<string, LiveBus>>(new Map());
  private readonly removedAt = new Map<string, { at: number; recordedAtMs: number | null }>();
  private readonly unknownRequestedAt = new Map<string, number>();
  private readonly joinedLine = new WeakMap<HubConnection, string | null>();
  private hub: HubConnection | null = null;
  private lineId: string | null = null;
  private running = false;
  private hasConnected = false;
  private swapping = false;
  private restartAttempt = 0;
  private snapshotAttempt = 0;
  private snapshotSubscription: Subscription | null = null;
  private restartTimer: ReturnType<typeof setTimeout> | undefined;
  private snapshotTimer: ReturnType<typeof setTimeout> | undefined;
  private refreshTimer: ReturnType<typeof setTimeout> | undefined;
  private tickTimer: ReturnType<typeof setInterval> | undefined;

  readonly buses = computed(() => [...this.busesById().values()]);
  readonly hubStatus = signal<HubStatus>('idle');
  readonly snapshotStatus = signal<SnapshotStatus>('idle');
  readonly now = signal(Date.now());
  readonly clockOffsetMs = computed(() => this.session.serverClockOffsetMs());
  readonly lastUpdateAt = signal<number | null>(null);
  readonly lineUnavailable = signal(false);

  constructor() {
    const renewed = this.session.renewed$.subscribe(() => void this.renewConnection());
    inject(DestroyRef).onDestroy(() => {
      renewed.unsubscribe();
      void this.stop();
    });
  }

  bus(busId: string | null): LiveBus | null {
    return busId === null ? null : (this.busesById().get(busId) ?? null);
  }

  parkedBus(busId: string | null): LiveBus | null {
    return busId === null ? null : (this.parkedById().get(busId) ?? null);
  }

  start(): void {
    if (this.running) {
      return;
    }
    this.running = true;
    this.tickTimer = setInterval(() => this.tick(), TICK_MS);
    void this.connect();
    this.loadSnapshot();
  }

  async stop(): Promise<void> {
    this.running = false;
    clearInterval(this.tickTimer);
    clearTimeout(this.restartTimer);
    clearTimeout(this.snapshotTimer);
    clearTimeout(this.refreshTimer);
    this.refreshTimer = undefined;
    this.snapshotSubscription?.unsubscribe();
    const hub = this.hub;
    this.hub = null;
    this.hubStatus.set('idle');
    await hub?.stop();
  }

  setLine(lineId: string | null): void {
    if (lineId === this.lineId) {
      return;
    }
    this.lineId = lineId;
    this.lineUnavailable.set(false);
    this.busesById.set(new Map());
    this.parkedById.set(new Map());
    this.removedAt.clear();
    this.unknownRequestedAt.clear();
    this.lastUpdateAt.set(null);
    this.snapshotStatus.set('idle');
    this.snapshotAttempt = 0;
    this.loadSnapshot();
    const hub = this.hub;
    if (this.running && hub?.state === HubConnectionState.Connected) {
      void this.changeLine(hub);
    }
  }

  private async connect(): Promise<void> {
    clearTimeout(this.restartTimer);
    if (!this.running) {
      return;
    }
    const hub = this.createHub(this.hubUrl);
    this.hub = hub;
    this.attach(hub);
    this.hubStatus.set(this.hasConnected ? 'reconnecting' : 'connecting');
    try {
      await hub.start();
      await this.join(hub);
    } catch (error) {
      if (this.hub === hub && isLineNotFound(error)) {
        this.onConnected();
        return;
      }
      if (this.hub === hub) {
        this.hub = null;
        void hub.stop();
        this.hubStatus.set('disconnected');
        this.scheduleRestart();
      }
      return;
    }
    if (this.hub !== hub) {
      void hub.stop();
      return;
    }
    this.onConnected();
  }

  private onConnected(): void {
    const reconnected = this.hasConnected;
    this.hasConnected = true;
    this.restartAttempt = 0;
    this.hubStatus.set('connected');
    if (reconnected) {
      this.loadSnapshot();
    }
  }

  private attach(hub: HubConnection): void {
    hub.on('BusMoved', (event: BusMoved) => this.applyMoved([event]));
    hub.on('BusRemoved', (removed: BusRemoved) => this.remove(removed));
    hub.onreconnecting(() => {
      if (hub === this.hub) {
        this.hubStatus.set('reconnecting');
      }
    });
    hub.onreconnected(() => {
      if (hub !== this.hub) {
        return;
      }
      this.joinedLine.delete(hub);
      this.join(hub).then(
        () => {
          if (hub === this.hub) {
            this.onConnected();
          }
        },
        (error: unknown) => {
          if (hub === this.hub && isLineNotFound(error)) {
            this.onConnected();
          } else {
            void hub.stop();
          }
        },
      );
    });
    hub.onclose(() => {
      if (hub !== this.hub || !this.running) {
        return;
      }
      this.hub = null;
      this.hubStatus.set('disconnected');
      this.scheduleRestart();
    });
  }

  private async join(hub: HubConnection): Promise<void> {
    const lineId = this.lineId;
    if (lineId === null) {
      this.joinedLine.set(hub, null);
      return;
    }
    let photo: BusMoved[] | null;
    try {
      photo = await hub.invoke<BusMoved[]>('JoinTenantLine', lineId);
    } catch (error) {
      if (isLineNotFound(error) && lineId === this.lineId) {
        this.lineUnavailable.set(true);
      }
      throw error;
    }
    this.joinedLine.set(hub, lineId);
    this.applyMoved(photo ?? []);
    if (lineId !== this.lineId && hub.state === HubConnectionState.Connected) {
      void this.changeLine(hub);
    }
  }

  private async changeLine(hub: HubConnection): Promise<void> {
    const previous = this.joinedLine.get(hub);
    this.joinedLine.delete(hub);
    try {
      if (previous) {
        await hub.invoke('LeaveTenantLine', previous);
      }
      await this.join(hub);
    } catch {
      return;
    }
  }

  private async renewConnection(): Promise<void> {
    const current = this.hub;
    if (!this.running || this.swapping || current?.state !== HubConnectionState.Connected) {
      return;
    }
    this.swapping = true;
    const next = this.createHub(this.hubUrl);
    this.attach(next);
    try {
      await next.start();
      await this.join(next);
    } catch (error) {
      if (isLineNotFound(error) && current === this.hub) {
        this.hub = next;
        await current.stop();
        return;
      }
      void next.stop();
      return;
    } finally {
      this.swapping = false;
    }
    if (!this.running || (this.hub !== current && this.hub !== null)) {
      void next.stop();
      return;
    }
    if (this.hub === null) {
      clearTimeout(this.restartTimer);
      this.hub = next;
      this.onConnected();
      return;
    }
    this.hub = next;
    await current.stop();
  }

  private scheduleRestart(): void {
    const delay = RESTART_DELAYS_MS[Math.min(this.restartAttempt, RESTART_DELAYS_MS.length - 1)];
    this.restartAttempt += 1;
    clearTimeout(this.restartTimer);
    this.restartTimer = setTimeout(() => void this.connect(), delay);
  }

  private loadSnapshot(): void {
    clearTimeout(this.snapshotTimer);
    clearTimeout(this.refreshTimer);
    this.refreshTimer = undefined;
    this.snapshotSubscription?.unsubscribe();
    const lineId = this.lineId;
    if (!this.running || lineId === null) {
      return;
    }
    const requestedAt = Date.now();
    if (this.snapshotStatus() === 'idle') {
      this.snapshotStatus.set('loading');
    }
    this.snapshotSubscription = this.live.listLiveBuses({ lineId }).subscribe({
      next: (items) => {
        this.snapshotAttempt = 0;
        this.applySnapshot(items, requestedAt);
        this.snapshotStatus.set('ready');
      },
      error: (error: unknown) => this.onSnapshotError(error),
    });
  }

  private onSnapshotError(error: unknown): void {
    const problem = readProblem(error);
    let delay: number;
    if (problem?.status === 503) {
      this.snapshotStatus.set('unavailable');
      delay = (problem.retryAfterSeconds ?? DEFAULT_RETRY_AFTER_SECONDS) * 1000;
    } else {
      this.snapshotStatus.set('error');
      delay =
        SNAPSHOT_RETRY_DELAYS_MS[
          Math.min(this.snapshotAttempt, SNAPSHOT_RETRY_DELAYS_MS.length - 1)
        ];
      this.snapshotAttempt += 1;
    }
    this.snapshotTimer = setTimeout(() => this.loadSnapshot(), delay);
  }

  private applySnapshot(items: readonly AdminLiveBusResponse[], requestedAt: number): void {
    const stamp = Date.now();
    const current = this.busesById();
    const next = new Map<string, LiveBus>();
    const parked = new Map(this.parkedById());
    for (const item of items) {
      const removed = this.removedAt.get(item.busId);
      if (item.lineId !== this.lineId || (removed !== undefined && removed.at >= requestedAt)) {
        continue;
      }
      const fresh = fromSnapshot(item, stamp);
      const known = current.get(item.busId);
      next.set(
        item.busId,
        known && known.recordedAtMs > fresh.recordedAtMs
          ? {
              ...known,
              shiftId: fresh.shiftId,
              driverName: fresh.driverName,
              plate: known.plate ?? fresh.plate,
              tripSequence:
                known.direction === fresh.direction ? fresh.tripSequence : known.tripSequence,
            }
          : fresh,
      );
      parked.delete(item.busId);
      this.unknownRequestedAt.delete(item.busId);
    }
    for (const [busId, known] of current) {
      if (!next.has(busId) && (known.updatedAt >= requestedAt || known.shiftId === null)) {
        next.set(busId, known);
      }
    }
    this.parkedById.set(parked);
    this.busesById.set(next);
    this.lastUpdateAt.set(stamp);
  }

  private applyMoved(events: readonly BusMoved[]): void {
    const stamp = Date.now();
    const current = this.busesById();
    let next: Map<string, LiveBus> | null = null;
    const unknown: string[] = [];
    for (const event of events) {
      const recordedAtMs = Date.parse(event.recordedAt);
      if (event.lineId !== this.lineId || Number.isNaN(recordedAtMs)) {
        continue;
      }
      const known = (next ?? current).get(event.busId) ?? null;
      if (known && recordedAtMs <= known.recordedAtMs) {
        continue;
      }
      const removedRecordedAtMs = known ? null : this.removedAt.get(event.busId)?.recordedAtMs;
      if (removedRecordedAtMs != null && recordedAtMs <= removedRecordedAtMs) {
        continue;
      }
      const parked = known ? null : (this.parkedById().get(event.busId) ?? null);
      if (parked && recordedAtMs <= parked.recordedAtMs) {
        continue;
      }
      if (parked) {
        this.unpark(event.busId);
      }
      const bus = fromBusMoved(event, known ?? parked, stamp);
      next ??= new Map(current);
      next.set(event.busId, bus);
      if (bus.shiftId === null) {
        unknown.push(event.busId);
      }
    }
    if (next) {
      this.busesById.set(next);
      this.lastUpdateAt.set(stamp);
    }
    for (const busId of unknown) {
      this.requestRefresh(busId, stamp);
    }
  }

  private remove(removed: BusRemoved): void {
    if (removed.lineId !== this.lineId) {
      return;
    }
    const current = this.busesById();
    const known = current.get(removed.busId);
    if (known && known.direction !== removed.direction) {
      return;
    }
    this.removedAt.set(removed.busId, {
      at: Date.now(),
      recordedAtMs: known?.recordedAtMs ?? null,
    });
    if (!known) {
      return;
    }
    const next = new Map(current);
    next.delete(removed.busId);
    if (removed.reason === 'DirectionChanged') {
      this.parkedById.update((parked) => new Map(parked).set(removed.busId, known));
    } else {
      this.unpark(removed.busId);
    }
    this.busesById.set(next);
  }

  private unpark(busId: string): void {
    if (this.parkedById().has(busId)) {
      this.parkedById.update((parked) => {
        const next = new Map(parked);
        next.delete(busId);
        return next;
      });
    }
  }

  private requestRefresh(busId: string, now: number): void {
    const last = this.unknownRequestedAt.get(busId);
    if (last !== undefined && now - last < UNKNOWN_BUS_COOLDOWN_MS) {
      return;
    }
    this.unknownRequestedAt.set(busId, now);
    this.refreshTimer ??= setTimeout(() => {
      this.refreshTimer = undefined;
      if (this.buses().some((bus) => bus.shiftId === null)) {
        this.loadSnapshot();
      }
    }, UNKNOWN_BUS_DEBOUNCE_MS);
  }

  private tick(): void {
    const now = Date.now();
    const offset = this.clockOffsetMs();
    this.now.set(now);
    this.busesById.set(withoutExpired(this.busesById(), now, offset));
    this.parkedById.set(withoutExpired(this.parkedById(), now, offset));
    for (const [busId, removed] of this.removedAt) {
      if (now - removed.at > REMOVED_MEMORY_MS) {
        this.removedAt.delete(busId);
      }
    }
  }
}

function withoutExpired(
  buses: ReadonlyMap<string, LiveBus>,
  now: number,
  offset: number,
): ReadonlyMap<string, LiveBus> {
  const expired = [...buses.values()].filter((bus) => busAgeMs(bus, now, offset) > DROP_AFTER_MS);
  if (expired.length === 0) {
    return buses;
  }
  const next = new Map(buses);
  for (const bus of expired) {
    next.delete(bus.busId);
  }
  return next;
}

function isLineNotFound(error: unknown): boolean {
  return error instanceof Error && error.message.includes(LINE_NOT_FOUND_PREFIX);
}
