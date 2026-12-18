import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { Subject } from 'rxjs';
import { AlertResponse } from '../../api/models/alert-response';
import { PagedResultOfAlertResponse } from '../../api/models/paged-result-of-alert-response';
import { AlertsService } from '../../api/services/alerts.service';
import { EtagPoller } from '../../core/api/etag-poller';
import { SessionStore } from '../../core/auth/session.store';

export const OPEN_ALERTS_POLL_MS = 15_000;
export const OPEN_ALERTS_PAGE_SIZE = 100;

export type OpenAlertsStatus = 'idle' | 'loading' | 'ready' | 'error';

interface AlertScope {
  lineId: string | null;
}

@Injectable()
export class OpenAlertsFeed {
  private readonly service = inject(AlertsService);
  private readonly session = inject(SessionStore);
  private readonly scope = signal<AlertScope | null>(null);
  private readonly items = signal<AlertResponse[]>([]);
  private readonly totalCount = signal(0);
  private readonly state = signal<OpenAlertsStatus>('idle');
  private readonly checked = signal(Date.now());
  private readonly openedAlerts = new Subject<AlertResponse[]>();
  private knownIds: Set<string> | null = null;

  readonly alerts = this.items.asReadonly();
  readonly total = this.totalCount.asReadonly();
  readonly status = this.state.asReadonly();
  readonly checkedAt = this.checked.asReadonly();
  readonly opened = this.openedAlerts.asObservable();
  readonly clockOffsetMs = computed(() => this.session.serverClockOffsetMs());
  readonly byBus = computed(() => {
    const result = new Map<string, AlertResponse[]>();
    for (const alert of this.items()) {
      result.set(alert.busId, [...(result.get(alert.busId) ?? []), alert]);
    }
    return result;
  });

  private readonly poller = new EtagPoller<PagedResultOfAlertResponse>({
    intervalMs: OPEN_ALERTS_POLL_MS,
    request: (context) =>
      this.service.listAlerts$Response(
        {
          status: 'Open',
          lineId: this.scope()?.lineId ?? undefined,
          page: 1,
          pageSize: OPEN_ALERTS_PAGE_SIZE,
        },
        context,
      ),
    onValue: (page) => this.apply(page),
    onNotModified: () => {
      this.checked.set(Date.now());
      this.state.set('ready');
    },
    onError: () => {
      this.checked.set(Date.now());
      this.state.set('error');
    },
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.poller.stop();
      this.openedAlerts.complete();
    });
  }

  watch(lineId: string | null): void {
    const current = this.scope();
    if (current !== null && current.lineId === lineId) {
      return;
    }
    this.scope.set({ lineId });
    this.items.set([]);
    this.totalCount.set(0);
    this.state.set('loading');
    this.knownIds = null;
    this.poller.restart();
  }

  stop(): void {
    this.scope.set(null);
    this.items.set([]);
    this.totalCount.set(0);
    this.state.set('idle');
    this.knownIds = null;
    this.poller.stop();
  }

  refresh(): void {
    this.poller.refresh();
  }

  keepPollingWhenHidden(keep: boolean): void {
    this.poller.setPauseWhenHidden(!keep);
  }

  replace(alert: AlertResponse): void {
    this.items.update((items) => items.map((item) => (item.id === alert.id ? alert : item)));
  }

  private apply(page: PagedResultOfAlertResponse): void {
    const previous = this.knownIds;
    if (previous !== null) {
      const added = page.items.filter((alert) => !previous.has(alert.id));
      if (added.length > 0) {
        this.openedAlerts.next(added);
      }
    }
    this.knownIds = new Set(page.items.map((alert) => alert.id));
    this.items.set(page.items);
    this.totalCount.set(page.total);
    this.checked.set(Date.now());
    this.state.set('ready');
  }
}
