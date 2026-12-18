import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { BusTripsTodayResponse } from '../../api/models/bus-trips-today-response';
import { TodayReportResponse } from '../../api/models/today-report-response';
import { ReportsService } from '../../api/services/reports.service';
import { formatCount } from '../../shared/format/number';
import { EtagPoller } from '../api/etag-poller';

export const TODAY_TRIPS_POLL_MS = 60_000;

export type TodayTripsStatus = 'idle' | 'loading' | 'ready' | 'error';

@Injectable()
export class TodayTripsFeed {
  private readonly service = inject(ReportsService);
  private readonly scope = signal<{ lineId: string | null } | null>(null);
  private readonly value = signal<TodayReportResponse | null>(null);
  private readonly state = signal<TodayTripsStatus>('idle');

  readonly report = this.value.asReadonly();
  readonly status = this.state.asReadonly();
  readonly byBus = computed(
    () =>
      new Map<string, BusTripsTodayResponse>(
        (this.value()?.byBus ?? []).map((item) => [item.busId, item]),
      ),
  );

  private readonly poller = new EtagPoller<TodayReportResponse>({
    intervalMs: TODAY_TRIPS_POLL_MS,
    request: (context) =>
      this.service.getTodayReport$Response({ lineId: this.scope()?.lineId ?? undefined }, context),
    onValue: (report) => {
      this.value.set(report);
      this.state.set('ready');
    },
    onNotModified: () => this.state.set('ready'),
    onError: () => this.state.set('error'),
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.poller.stop());
  }

  watch(lineId: string | null): void {
    const current = this.scope();
    if (current !== null && current.lineId === lineId) {
      return;
    }
    this.scope.set({ lineId });
    this.value.set(null);
    this.state.set('loading');
    this.poller.restart();
  }

  stop(): void {
    this.scope.set(null);
    this.value.set(null);
    this.state.set('idle');
    this.poller.stop();
  }
}

export interface TripCounts {
  completedTrips: number;
  incompleteTrips: number;
  pendingTrips: number;
}

export function todayTripsExtras(trips: TripCounts | null | undefined): string {
  const parts: string[] = [];
  if (trips && trips.incompleteTrips > 0) {
    parts.push(
      `${formatCount(trips.incompleteTrips)} ${trips.incompleteTrips === 1 ? 'incompleta' : 'incompletas'}`,
    );
  }
  if (trips && trips.pendingTrips > 0) {
    parts.push(`${formatCount(trips.pendingTrips)} en curso o por medir`);
  }
  return parts.join(' · ');
}

export function todayTripsText(trips: TripCounts | null | undefined): string {
  const completed = trips?.completedTrips ?? 0;
  const extras = todayTripsExtras(trips);
  const main = `${formatCount(completed)} ${completed === 1 ? 'completa' : 'completas'}`;
  return extras ? `${main} · ${extras}` : main;
}
