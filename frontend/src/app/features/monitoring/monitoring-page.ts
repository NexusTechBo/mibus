import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  afterNextRender,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { of } from 'rxjs';
import { Direction } from '../../api/models/direction';
import { PublicService } from '../../api/services/public.service';
import { ShiftsService } from '../../api/services/shifts.service';
import { RouterLink } from '@angular/router';
import { SessionStore } from '../../core/auth/session.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { EmptyState } from '../../shared/ui/empty-state';
import { formatLongDateLaPaz } from '../../shared/format/date-time';
import { MapAdapter } from '../../shared/map/map-adapter';
import { MapView } from '../../shared/map/map-view';
import { BusDetails, TrackState } from './bus-details';
import { DIRECTIONS, LiveBus } from './live-bus';
import {
  busAgeMs,
  BusStatus,
  busStatus,
  directionSpacing,
  formatAgo,
  formatDistance,
  formatHeadway,
  formatMinutes,
} from './live-indicators';
import {
  busLabel,
  DIRECTION_LABELS,
  OCCUPANCY_CLASSES,
  OCCUPANCY_LABELS,
  STATUS_CHIP_CLASSES,
  STATUS_LABELS,
} from './labels';
import { busCollection, MonitoringMap, routeCollection, trackCollection } from './monitoring-map';
import { TenantLiveService } from './tenant-live.service';

const INTERNAL_NUMBER_ORDER = new Intl.Collator('es', { numeric: true });

export const TRACK_WINDOW_MS = 60 * 60 * 1000;
export const TRACK_REFRESH_MS = 60 * 1000;

type DirectionFilter = 'all' | Direction;
type StatusFilter = 'all' | BusStatus;

interface BusRow {
  bus: LiveBus;
  status: BusStatus;
  label: string;
  detail: string;
  chipClass: string;
  occupancyLabel: string | null;
  occupancyClass: string;
}

@Component({
  selector: 'app-monitoring-page',
  imports: [MapView, BusDetails, RouterLink, EmptyState],
  providers: [TenantLiveService],
  templateUrl: './monitoring-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown.escape)': 'onEscape($event)',
    '(document:fullscreenchange)': 'onFullscreenChange()',
  },
})
export class MonitoringPage {
  protected readonly lines = inject(LineSelectionStore);
  private readonly session = inject(SessionStore);
  protected readonly isTenantAdmin = computed(() => this.session.role() === 'TenantAdmin');
  protected readonly live = inject(TenantLiveService);
  private readonly publicService = inject(PublicService);
  private readonly shifts = inject(ShiftsService);
  private readonly screen = viewChild.required<ElementRef<HTMLElement>>('screen');
  private readonly details = viewChild(BusDetails);
  private readonly injector = inject(Injector);

  protected readonly directionLabels = DIRECTION_LABELS;
  protected readonly statusLabels = STATUS_LABELS;
  protected readonly directionFilter = signal<DirectionFilter>('all');
  protected readonly statusFilter = signal<StatusFilter>('all');
  protected readonly selectedBusId = signal<string | null>(null);
  protected readonly tvMode = signal(false);
  private readonly map = signal<MonitoringMap | null>(null);

  protected readonly line = this.lines.selectedLine;
  protected readonly today = computed(() => formatLongDateLaPaz(new Date(this.live.now())));
  protected readonly updatedText = computed(() => {
    const last = this.live.lastUpdateAt();
    return last === null ? null : `actualizado ${formatAgo(this.live.now() - last)}`;
  });

  private readonly lineDetail = rxResource({
    params: () => this.lines.selectedLineId() ?? undefined,
    stream: ({ params }) => this.publicService.getPublicLine({ id: params }),
  });
  protected readonly routesFailed = computed(() => this.lineDetail.status() === 'error');
  private readonly routes = computed(() =>
    this.lineDetail.hasValue() ? this.lineDetail.value().routes : [],
  );
  protected readonly destinations = computed(() =>
    Object.fromEntries(this.routes().map((route) => [route.direction, route.toName])),
  );
  protected readonly visibleDirections = computed<readonly Direction[]>(() => {
    const filter = this.directionFilter();
    return filter === 'all' ? DIRECTIONS : [filter];
  });

  private readonly statuses = computed(() => {
    const now = this.live.now();
    const offset = this.live.clockOffsetMs();
    return new Map(
      this.live.buses().map((bus) => [bus.busId, busStatus(bus, now, offset)] as const),
    );
  });
  private readonly statusOf = (bus: LiveBus): BusStatus =>
    this.statuses().get(bus.busId) ?? 'stale';

  private readonly directionBuses = computed(() => {
    const directions = this.visibleDirections();
    return this.live.buses().filter((bus) => directions.includes(bus.direction));
  });
  private readonly visibleBuses = computed(() => {
    const filter = this.statusFilter();
    const buses = this.directionBuses();
    return filter === 'all' ? buses : buses.filter((bus) => this.statusOf(bus) === filter);
  });

  protected readonly counts = computed(() => {
    const counts: Record<BusStatus, number> = { onRoute: 0, offRoute: 0, stale: 0 };
    for (const bus of this.directionBuses()) {
      counts[this.statusOf(bus)] += 1;
    }
    return { ...counts, total: this.directionBuses().length };
  });

  protected readonly spacing = computed(() => {
    const buses = this.live.buses();
    return this.visibleDirections().map((direction) => {
      const result = directionSpacing(direction, buses, (bus) => this.statusOf(bus) === 'onRoute');
      return {
        direction,
        label: this.directionName(direction),
        headway: formatHeadway(result.headwaySeconds),
        busCount: result.busCount,
        hasHeadway: result.headwaySeconds !== null,
        bunched: result.bunched.map(
          (gap) =>
            `${busLabel(gap.behind.internalNumber)} y ${busLabel(gap.ahead.internalNumber)} amontonados: ${formatDistance(gap.gapM)} (${formatMinutes(gap.gapSeconds)})`,
        ),
        longGaps: result.longGaps.map(
          (gap) =>
            `Hueco de ${formatMinutes(gap.gapSeconds)} entre ${busLabel(gap.behind.internalNumber)} y ${busLabel(gap.ahead.internalNumber)} (${formatDistance(gap.gapM)})`,
        ),
      };
    });
  });

  protected readonly rows = computed<BusRow[]>(() => {
    const now = this.live.now();
    const offset = this.live.clockOffsetMs();
    return [...this.visibleBuses()]
      .sort((a, b) => INTERNAL_NUMBER_ORDER.compare(a.internalNumber ?? '', b.internalNumber ?? ''))
      .map((bus) => {
        const status = this.statusOf(bus);
        return {
          bus,
          status,
          label: bus.internalNumber ?? '?',
          detail: rowDetail(bus, status, now, offset),
          chipClass: STATUS_CHIP_CLASSES[status],
          occupancyLabel: bus.occupancy ? OCCUPANCY_LABELS[bus.occupancy] : null,
          occupancyClass: bus.occupancy ? OCCUPANCY_CLASSES[bus.occupancy] : '',
        };
      });
  });

  protected readonly selectedParked = computed(
    () => !this.live.bus(this.selectedBusId()) && !!this.live.parkedBus(this.selectedBusId()),
  );
  protected readonly selectedBus = computed(
    () => this.live.bus(this.selectedBusId()) ?? this.live.parkedBus(this.selectedBusId()),
  );
  protected readonly selectedStatus = computed<BusStatus>(() => {
    const bus = this.selectedBus();
    return bus ? this.statusOf(bus) : 'stale';
  });
  private readonly selectedShiftId = computed(() => this.selectedBus()?.shiftId ?? undefined);

  private readonly track = rxResource({
    params: () => this.selectedShiftId(),
    stream: ({ params }) =>
      params
        ? this.shifts.getShiftTrack({
            id: params,
            since: new Date(Date.now() - TRACK_WINDOW_MS).toISOString(),
          })
        : of(null),
  });
  protected readonly trackState = computed<TrackState>(() => {
    if (!this.selectedShiftId()) {
      return 'unavailable';
    }
    if (this.track.status() === 'error') {
      return 'error';
    }
    if (!this.track.hasValue()) {
      return 'loading';
    }
    return this.track.value()?.geometry ? 'ready' : 'empty';
  });

  private readonly busFeatures = computed(() =>
    busCollection(this.visibleBuses(), this.statusOf, this.selectedBusId()),
  );
  private readonly routeFeatures = computed(() =>
    routeCollection(this.routes(), this.visibleDirections()),
  );
  private readonly trackFeatures = computed(() =>
    trackCollection(
      this.selectedBus() && this.track.hasValue() ? this.track.value()?.geometry : null,
    ),
  );

  constructor() {
    this.live.start();
    effect(() => {
      const lineId = this.lines.selectedLineId();
      untracked(() => {
        this.live.setLine(lineId);
        this.selectedBusId.set(null);
      });
    });
    effect(() => this.map()?.setBuses(this.busFeatures()));
    effect(() =>
      this.map()?.setRoutes(
        this.routeFeatures(),
        this.routes().length > 0 ? (this.lines.selectedLineId() ?? null) : null,
      ),
    );
    effect(() => this.map()?.setTrack(this.trackFeatures()));
    const trackTimer = setInterval(() => {
      if (this.selectedShiftId() && !this.track.isLoading()) {
        this.track.reload();
      }
    }, TRACK_REFRESH_MS);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(trackTimer);
      this.map()?.destroy();
      if (document.fullscreenElement) {
        void document.exitFullscreen().catch(() => undefined);
      }
    });
  }

  protected onMapReady(adapter: MapAdapter): void {
    this.map()?.destroy();
    this.map.set(new MonitoringMap(adapter, (busId) => this.showDetails(busId)));
  }

  protected select(busId: string): void {
    if (this.selectedBusId() === busId) {
      this.selectedBusId.set(null);
      return;
    }
    this.showDetails(busId);
  }

  private showDetails(busId: string): void {
    this.selectedBusId.set(busId);
    afterNextRender(() => this.details()?.focusHeading(), { injector: this.injector });
  }

  private focusAfterRender(...ids: string[]): void {
    afterNextRender(
      () => {
        for (const id of ids) {
          const element = document.getElementById(id);
          if (element) {
            element.focus();
            return;
          }
        }
      },
      { injector: this.injector },
    );
  }

  protected closeDetails(): void {
    const busId = this.selectedBusId();
    this.selectedBusId.set(null);
    this.focusAfterRender(
      `bus-${busId}`,
      this.tvMode() ? 'salir-pantalla-completa' : 'pantalla-completa',
    );
  }

  protected setDirection(filter: DirectionFilter): void {
    this.directionFilter.set(filter);
  }

  protected setStatus(value: string): void {
    this.statusFilter.set(isStatusFilter(value) ? value : 'all');
  }

  protected directionName(direction: Direction): string {
    const destination = this.destinations()[direction];
    return destination
      ? `${DIRECTION_LABELS[direction]} · hacia ${destination}`
      : DIRECTION_LABELS[direction];
  }

  protected async enterTvMode(): Promise<void> {
    this.tvMode.set(true);
    const element = this.screen().nativeElement;
    if (element.requestFullscreen && !document.fullscreenElement) {
      await element.requestFullscreen().catch(() => undefined);
    }
  }

  protected async exitTvMode(): Promise<void> {
    this.tvMode.set(false);
    this.focusAfterRender('pantalla-completa');
    if (document.fullscreenElement) {
      await document.exitFullscreen().catch(() => undefined);
    }
  }

  protected onFullscreenChange(): void {
    if (!document.fullscreenElement && this.tvMode()) {
      this.tvMode.set(false);
      this.focusAfterRender('pantalla-completa');
    }
  }

  protected onEscape(event: Event): void {
    if (event.defaultPrevented) {
      return;
    }
    if (this.selectedBusId()) {
      event.preventDefault();
      this.closeDetails();
    } else if (this.tvMode()) {
      event.preventDefault();
      void this.exitTvMode();
    }
  }
}

function rowDetail(bus: LiveBus, status: BusStatus, now: number, offset: number): string {
  const direction = DIRECTION_LABELS[bus.direction];
  switch (status) {
    case 'stale':
      return `${direction} · Sin actualizar ${formatAgo(busAgeMs(bus, now, offset))}`;
    case 'offRoute':
      return bus.offRouteM === null
        ? `${direction} · Fuera de ruta`
        : `${direction} · Fuera de ruta, a ${formatDistance(bus.offRouteM)}`;
    case 'onRoute':
      return `${direction} · En ruta`;
  }
}

function isStatusFilter(value: string): value is StatusFilter {
  return value === 'all' || value === 'onRoute' || value === 'offRoute' || value === 'stale';
}
