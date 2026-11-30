import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { httpResource } from '@angular/common/http';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { formatTimeLaPaz } from '../../shared/format/date-time';
import { LiveTrackingService } from './live-tracking.service';
import { toStatsView } from './stats-view';
import { ConnectionStatus, Direction } from './tracking.models';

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

const DIRECTION_LABELS: Record<Direction, string> = { Outbound: 'Ida', Inbound: 'Vuelta' };

const speedFormatter = new Intl.NumberFormat('es-BO', { maximumFractionDigits: 1 });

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
    return this.tracking.buses().map((bus) => ({
      busId: bus.busId,
      direction: DIRECTION_LABELS[bus.direction] ?? bus.direction,
      lat: bus.lat.toFixed(5),
      lng: bus.lng.toFixed(5),
      speed: `${speedFormatter.format(bus.speedKmh)} km/h`,
      heading: `${Math.round(bus.heading)}°`,
      ageSeconds: Math.max(0, Math.round((now - Date.parse(bus.recordedAt)) / 1000)),
      recordedAt: formatTimeLaPaz(bus.recordedAt),
    }));
  });

  protected readonly statsUrl = `${inject(API_BASE_URL)}/poc/stats`;
  protected readonly stats = httpResource<unknown>(() => this.statsUrl);
  protected readonly statsView = computed(() =>
    this.stats.hasValue() ? toStatsView(this.stats.value()) : null,
  );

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
