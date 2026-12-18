import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  input,
  output,
  viewChild,
} from '@angular/core';
import { AlertResponse } from '../../api/models/alert-response';
import { formatLaPaz, formatTimeLaPaz } from '../../shared/format/date-time';
import { Icon } from '../../shared/ui/icon';
import { ALERT_TYPE_LABELS } from '../alerts/alert-labels';
import { LiveBus } from './live-bus';
import { busAgeMs, BusStatus, formatAgo, formatDistance } from './live-indicators';
import {
  ALERT_STATUS_LABEL,
  busLabel,
  DIRECTION_LABELS,
  OCCUPANCY_CLASSES,
  OCCUPANCY_LABELS,
  STATUS_CHIP_CLASSES,
  STATUS_LABELS,
} from './labels';

export type TrackState = 'loading' | 'ready' | 'empty' | 'error' | 'unavailable';

@Component({
  selector: 'app-bus-details',
  imports: [Icon],
  template: `
    <div class="flex items-start gap-3">
      <span
        class="flex size-11 shrink-0 items-center justify-center rounded-control text-sm font-bold"
        [class]="chipClass()"
        aria-hidden="true"
        >{{ bus().internalNumber ?? '?' }}</span
      >
      <div class="flex min-w-0 grow flex-col">
        <h2 #heading tabindex="-1" class="text-lg font-bold outline-none">{{ title() }}</h2>
        <p class="text-sm text-muted">{{ bus().plate ?? 'Sin placa' }} · {{ statusLabel() }}</p>
      </div>
      <button
        type="button"
        class="flex size-11 shrink-0 items-center justify-center rounded-button hover:bg-background"
        (click)="closed.emit()"
      >
        <app-icon name="close" [size]="20" />
        <span class="sr-only">Cerrar detalle del bus</span>
      </button>
    </div>

    <dl class="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
      @if (alertTexts().length > 0) {
        <dt class="font-semibold text-danger">Alertas</dt>
        <dd>
          <ul class="flex flex-col gap-0.5">
            @for (text of alertTexts(); track $index) {
              <li class="font-semibold text-danger">{{ text }}</li>
            }
          </ul>
        </dd>
      }
      <dt class="text-muted">Chofer</dt>
      <dd class="font-medium">{{ bus().driverName ?? 'Cargando chofer…' }}</dd>
      <dt class="text-muted">Sentido</dt>
      <dd>{{ directionLabel() }}</dd>
      @if (todayTrips()) {
        <dt class="text-muted">Vueltas hoy</dt>
        <dd>{{ todayTrips() }}</dd>
      }
      <dt class="text-muted">Ocupación</dt>
      <dd>
        @if (bus().occupancy; as occupancy) {
          <span class="rounded-pill px-2 py-0.5 text-xs font-semibold" [class]="occupancyClass()">{{
            occupancyLabel()
          }}</span>
        } @else {
          <span class="text-muted">Sin dato reciente</span>
        }
      </dd>
      <dt class="text-muted">Velocidad</dt>
      <dd>{{ speed() }}</dd>
      <dt class="text-muted">Avance</dt>
      <dd>{{ progress() }}</dd>
      <dt class="text-muted">Última posición</dt>
      <dd>{{ lastUpdate() }}</dd>
      <dt class="text-muted">Fuera de ruta</dt>
      <dd [class.font-semibold]="bus().offRoute" [class.text-danger]="bus().offRoute">
        {{ offRoute() }}
      </dd>
    </dl>

    <p class="flex items-center gap-2 text-sm" [class.text-muted]="trackState() !== 'ready'">
      <span class="h-1 w-5 shrink-0 rounded-full bg-user-location" aria-hidden="true"></span>
      {{ trackText() }}
    </p>
  `,
  host: { class: 'flex flex-col gap-4', role: 'region', 'aria-label': 'Bus seleccionado' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BusDetails {
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');

  readonly bus = input.required<LiveBus>();
  readonly status = input.required<BusStatus>();
  readonly changingDirection = input(false);
  readonly now = input.required<number>();
  readonly clockOffsetMs = input.required<number>();
  readonly destinations = input<Partial<Record<string, string | null>>>({});
  readonly trackState = input.required<TrackState>();
  readonly alerts = input<readonly AlertResponse[]>([]);
  readonly todayTrips = input('');
  readonly closed = output<void>();

  protected readonly title = computed(() => busLabel(this.bus().internalNumber));
  private readonly hasAlert = computed(() => this.alerts().length > 0);
  protected readonly statusLabel = computed(() => {
    if (this.changingDirection()) {
      return 'Cambiando de sentido…';
    }
    return this.hasAlert()
      ? `${ALERT_STATUS_LABEL} · ${STATUS_LABELS[this.status()]}`
      : STATUS_LABELS[this.status()];
  });
  protected readonly chipClass = computed(() => {
    if (this.changingDirection()) {
      return STATUS_CHIP_CLASSES.stale;
    }
    return this.hasAlert() ? STATUS_CHIP_CLASSES.alert : STATUS_CHIP_CLASSES[this.status()];
  });
  protected readonly alertTexts = computed(() =>
    this.alerts().map((alert) => {
      const state = alert.acknowledgedAt ? 'atendida' : 'sin atender';
      return `${ALERT_TYPE_LABELS[alert.type]} desde las ${formatLaPaz(alert.startedAt, 'time')} (${state})`;
    }),
  );
  protected readonly occupancyLabel = computed(() => {
    const occupancy = this.bus().occupancy;
    return occupancy ? OCCUPANCY_LABELS[occupancy] : '';
  });
  protected readonly occupancyClass = computed(() => {
    const occupancy = this.bus().occupancy;
    return occupancy ? OCCUPANCY_CLASSES[occupancy] : '';
  });
  protected readonly directionLabel = computed(() => {
    const bus = this.bus();
    const destination = this.destinations()[bus.direction];
    const trip = bus.tripSequence !== null ? ` · vuelta ${bus.tripSequence}` : '';
    return `${DIRECTION_LABELS[bus.direction]}${destination ? ` hacia ${destination}` : ''}${trip}`;
  });
  protected readonly speed = computed(() => {
    const { speedKmh, avgSpeedKmh } = this.bus();
    if (speedKmh === null && avgSpeedKmh === null) {
      return 'Sin dato';
    }
    const current = speedKmh === null ? 'Sin dato' : `${Math.round(speedKmh)} km/h`;
    return avgSpeedKmh === null ? current : `${current} (promedio ${Math.round(avgSpeedKmh)} km/h)`;
  });
  protected readonly progress = computed(() => {
    const { progressM, routeLengthM, offRoute } = this.bus();
    if (progressM === null || routeLengthM === null || routeLengthM <= 0) {
      return offRoute ? 'Sin avance: está fuera de la ruta' : 'Sin dato';
    }
    const percent = Math.round((Math.min(progressM, routeLengthM) / routeLengthM) * 100);
    return `${percent} % · ${formatDistance(progressM)} de ${formatDistance(routeLengthM)}`;
  });
  protected readonly lastUpdate = computed(
    () =>
      `${formatAgo(busAgeMs(this.bus(), this.now(), this.clockOffsetMs()))} · ${formatTimeLaPaz(this.bus().recordedAt)}`,
  );
  protected readonly offRoute = computed(() => {
    const { offRoute, offRouteM } = this.bus();
    if (!offRoute) {
      return 'No';
    }
    return offRouteM === null ? 'Sí' : `Sí, a ${formatDistance(offRouteM)} del recorrido`;
  });
  protected readonly trackText = computed(() => {
    switch (this.trackState()) {
      case 'loading':
        return 'Cargando el rastro de la última hora…';
      case 'ready':
        return 'Rastro de la última hora en el mapa';
      case 'empty':
        return 'Sin recorrido grabado en la última hora';
      case 'error':
        return 'No se pudo cargar el rastro. Se reintentará en un minuto.';
      case 'unavailable':
        return 'El rastro aparece cuando se conozca el turno del bus.';
    }
  });

  focusHeading(): void {
    this.heading().nativeElement.focus();
  }
}
