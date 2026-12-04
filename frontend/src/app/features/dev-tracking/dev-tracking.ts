import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { LiveTrackingService } from './live-tracking.service';
import { toBusRow } from './bus-row';
import { ConnectionStatus } from './tracking.models';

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
  protected readonly lineNotFound = this.tracking.lineNotFound;
  protected readonly statusLabel = computed(() => STATUS_LABELS[this.status()]);
  protected readonly statusClass = computed(() => STATUS_CLASSES[this.status()]);

  protected readonly rows = computed(() => {
    const now = this.now();
    return this.tracking.buses().map((bus) => toBusRow(bus, now));
  });

  constructor() {
    void this.tracking.start();
    const clock = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(clock));
  }
}
