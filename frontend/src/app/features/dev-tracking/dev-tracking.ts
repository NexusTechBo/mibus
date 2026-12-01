import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { HttpErrorResponse, httpResource } from '@angular/common/http';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { LiveTrackingService } from './live-tracking.service';
import { toStatsView } from './stats-view';
import { toBusRow } from './bus-row';
import { ConnectionStatus } from './tracking.models';

const STATS_POLL_MS = 5000;

const STATUS_LABELS: Record<ConnectionStatus, string> = {
  disconnected: 'Desconectado',
  connecting: 'Conectando…',
  connected: 'Conectado',
  reconnecting: 'Reconectando…',
};

const STATUS_CLASSES: Record<ConnectionStatus, string> = {
  disconnected: 'bg-[#FDE7E5] text-[#A11A10]',
  connecting: 'bg-[#FCEFD2] text-[#7A4F00]',
  connected: 'bg-[#E2F3E9] text-[#17603C]',
  reconnecting: 'bg-[#FCEFD2] text-[#7A4F00]',
};

/** Herramienta de desarrollo para la PoC de tiempo real (Hito 1). No es una pantalla del producto. */
@Component({
  selector: 'app-dev-tracking',
  templateUrl: './dev-tracking.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [LiveTrackingService],
})
export class DevTracking {
  private readonly tracking = inject(LiveTrackingService);
  private readonly now = signal(Date.now());

  protected readonly lineId = this.tracking.lineId;
  protected readonly status = this.tracking.status;
  protected readonly reconnects = this.tracking.reconnects;
  protected readonly lastError = this.tracking.lastError;
  protected readonly statusLabel = computed(() => STATUS_LABELS[this.status()]);
  protected readonly statusClass = computed(() => STATUS_CLASSES[this.status()]);

  protected readonly rows = computed(() => {
    const now = this.now();
    return this.tracking.buses().map((bus) => toBusRow(bus, now));
  });

  protected readonly statsUrl = `${inject(API_BASE_URL)}/poc/stats`;
  protected readonly stats = httpResource<unknown>(() => this.statsUrl);
  protected readonly statsView = computed(() =>
    this.stats.hasValue() ? toStatsView(this.stats.value()) : null,
  );
  /** `/poc/stats` responde 404 si la petición no llega desde loopback (o pasa por un proxy). */
  protected readonly statsUnavailable = computed(() => {
    const error = this.stats.error();
    return error instanceof HttpErrorResponse && error.status === 404;
  });

  constructor() {
    void this.tracking.start();
    const clock = setInterval(() => this.now.set(Date.now()), 1000);
    const poll = setInterval(() => this.stats.reload(), STATS_POLL_MS);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(clock);
      clearInterval(poll);
    });
  }
}
