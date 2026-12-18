import { computed, inject, Injectable, signal } from '@angular/core';
import { AlertSummaryResponse } from '../../api/models/alert-summary-response';
import { AlertsService } from '../../api/services/alerts.service';
import { EtagPoller } from '../api/etag-poller';

export const ALERT_SUMMARY_POLL_MS = 30_000;

@Injectable({ providedIn: 'root' })
export class AlertSummaryStore {
  private readonly alerts = inject(AlertsService);
  private readonly value = signal<AlertSummaryResponse | null>(null);
  private tenantId: string | null = null;

  readonly summary = this.value.asReadonly();
  readonly pendingCount = computed(() => this.value()?.openUnacknowledged ?? 0);

  private readonly poller = new EtagPoller<AlertSummaryResponse>({
    intervalMs: ALERT_SUMMARY_POLL_MS,
    request: (context) => this.alerts.getAlertSummary$Response(undefined, context),
    onValue: (summary) => this.value.set(summary),
  });

  watch(tenantId: string | null): void {
    if (tenantId === this.tenantId) {
      return;
    }
    this.tenantId = tenantId;
    this.value.set(null);
    if (tenantId === null) {
      this.poller.stop();
    } else {
      this.poller.restart();
    }
  }

  refresh(): void {
    this.poller.refresh();
  }
}
