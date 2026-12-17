import { BreakpointObserver } from '@angular/cdk/layout';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, map, Observable, of, switchMap } from 'rxjs';
import { Direction } from '../../../api/models/direction';
import { PublishRouteResponse } from '../../../api/models/publish-route-response';
import { RouteResponse } from '../../../api/models/route-response';
import { RouteSummaryResponse } from '../../../api/models/route-summary-response';
import { ZoneResponse } from '../../../api/models/zone-response';
import { RoutesService } from '../../../api/services/routes.service';
import { ZonesService } from '../../../api/services/zones.service';
import { LineSelectionStore } from '../../../core/lines/line-selection.store';
import { DIRECTION_LABELS } from '../../../shared/format/direction';
import { PendingChanges } from '../../../shared/forms/pending-changes.guard';
import { isProblem, problemMessage } from '../../../shared/forms/problem-details';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { MapView } from '../../../shared/map/map-view';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../../shared/paging/all-pages';
import { Icon } from '../../../shared/ui/icon';
import { zoneRing } from '../zones/zone-map';
import { NewRouteStart, RouteStart } from './new-route-start';
import { createDraftFrom, openExistingDraft, ROUTES_PATH } from './route-drafts';
import { routeLandmarks, routeLine } from './route-edit-model';
import { RouteEditor } from './route-editor';
import {
  directionFromParam,
  oppositeDirection,
  ROUTE_PASSENGER_NOTICE,
  ROUTE_STATUS_CLASSES,
  ROUTE_STATUS_LABELS,
} from './route-labels';
import { RouteMap } from './route-map';
import { RouteReadOnly } from './route-read-only';

export const EDIT_ROUTES_QUERY = '(min-width: 1024px)';
export const CREATED_ROUTE_NOTICE = 'Borrador creado. Puede seguir editándolo y publicarlo.';

interface RouteTarget {
  lineId: string;
  lineCode: string;
  direction: Direction;
}

interface RouteContext {
  zones: ZoneResponse[];
  opposite: RouteResponse | null;
  reference: RouteResponse | null;
  hadPublished: boolean;
  draftId: string | null;
  publishedVersion: number | null;
}

function preferred(
  summaries: readonly RouteSummaryResponse[],
  direction: Direction,
): RouteSummaryResponse | undefined {
  const routes = summaries.filter((route) => route.direction === direction);
  return (
    routes.find((route) => route.status === 'Published') ??
    routes.find((route) => route.status === 'Draft')
  );
}

@Component({
  selector: 'app-route-page',
  imports: [RouterLink, Icon, MapView, NewRouteStart, RouteEditor, RouteReadOnly],
  template: `
    <div class="flex flex-col gap-4">
      <a [routerLink]="routesPath" class="btn-link self-start">
        <app-icon name="chevronLeft" [size]="16" />
        Volver a recorridos
      </a>

      @if (notFound()) {
        <section class="card flex flex-col items-start gap-2 p-5" role="alert">
          <h2 class="text-lg font-bold">No encontramos esta ruta</h2>
          <p class="text-sm text-muted">No existe, se eliminó o pertenece a otra central.</p>
        </section>
      } @else if (invalidNew()) {
        <section class="card flex flex-col items-start gap-2 p-5" role="alert">
          <h2 class="text-lg font-bold">No encontramos la línea o el sentido</h2>
          <p class="text-sm text-muted">
            Vuelva a recorridos y elija «Crear la ida» o «Crear la vuelta».
          </p>
        </section>
      } @else if (routeResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-5" role="alert">
          <p class="alert-danger">{{ routeError() }}</p>
          <button type="button" class="btn btn-secondary" (click)="routeResource.reload()">
            Reintentar
          </button>
        </div>
      } @else if (target(); as current) {
        <header class="flex flex-col gap-1">
          <h2 class="text-xl font-bold">
            Línea {{ current.lineCode }} · {{ directionLabels[current.direction] }}
          </h2>
          @if (route(); as loaded) {
            <p class="flex flex-wrap items-center gap-2 text-sm text-muted">
              Versión {{ loaded.version }}
              <span class="chip" [class]="statusClasses[loaded.status]">{{
                statusLabels[loaded.status]
              }}</span>
            </p>
          } @else {
            <p class="text-sm text-muted">Nuevo recorrido</p>
          }
        </header>

        <div class="flex flex-col gap-2" aria-live="polite">
          @if (notice(); as message) {
            <p class="alert-info" role="status">{{ message }}</p>
          }
          @if (error(); as message) {
            <p class="alert-danger" role="alert">{{ message }}</p>
          }
        </div>

        <div class="flex flex-wrap items-stretch gap-4">
          <div
            class="relative h-[55dvh] min-h-[360px] min-w-0 grow-[2] basis-[520px] overflow-hidden rounded-card border border-border lg:h-[640px]"
          >
            <app-map-view
              class="absolute inset-0"
              label="Mapa del recorrido"
              (ready)="onMapReady($event)"
            />
          </div>

          <aside class="card flex min-w-0 grow basis-[340px] flex-col" aria-label="Recorrido">
            @if (contextResource.status() === 'error') {
              <div class="flex flex-col items-start gap-3 p-4" role="alert">
                <p class="alert-danger">{{ contextError() }}</p>
                <button type="button" class="btn btn-secondary" (click)="contextResource.reload()">
                  Reintentar
                </button>
              </div>
            } @else if (context(); as ctx) {
              @if (showEditor()) {
                @if (adapter(); as mapAdapter) {
                  @if (routeMap(); as map) {
                    @if (isNew() && !start()) {
                      <app-new-route-start
                        [direction]="current.direction"
                        [opposite]="ctx.opposite"
                        (started)="start.set($event)"
                      />
                    } @else {
                      @for (key of editorKey(); track key) {
                        <app-route-editor
                          [route]="route() ?? null"
                          [lineId]="current.lineId"
                          [lineCode]="current.lineCode"
                          [direction]="current.direction"
                          [adapter]="mapAdapter"
                          [routeMap]="map"
                          [start]="start()"
                          [readOnly]="!wide()"
                          [canImportTrip]="ctx.hadPublished"
                          [previousVersion]="ctx.publishedVersion"
                          (created)="onCreated($event)"
                          (published)="onPublished($event)"
                          (deleted)="onDeleted()"
                          (reloadRequested)="routeResource.reload()"
                          (openDraft)="openDraft(current)"
                        />
                      }
                    }
                  }
                } @else {
                  <p class="p-4 text-sm text-muted" role="status">Cargando el mapa…</p>
                }
              } @else if (route(); as loaded) {
                <app-route-read-only
                  [route]="loaded"
                  [draftId]="ctx.draftId"
                  [canCreateDraft]="wide()"
                  [creating]="creating()"
                  (createDraft)="createDraft(loaded)"
                />
              } @else {
                <p class="p-4 text-sm text-muted" role="status">
                  Para crear el recorrido use una computadora.
                </p>
              }
            } @else {
              <p class="p-4 text-sm text-muted" role="status">Cargando…</p>
            }
          </aside>
        </div>
      } @else {
        <p class="text-sm text-muted" role="status">Cargando recorrido…</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RoutePage implements PendingChanges {
  private readonly routesService = inject(RoutesService);
  private readonly zonesService = inject(ZonesService);
  private readonly router = inject(Router);
  private readonly lines = inject(LineSelectionStore);
  private readonly editor = viewChild(RouteEditor);
  private fittedKey: string | null = null;

  readonly id = input<string>();
  readonly linea = input<string>();
  readonly sentido = input<string>();

  protected readonly routesPath = ROUTES_PATH;
  protected readonly directionLabels = DIRECTION_LABELS;
  protected readonly statusLabels = ROUTE_STATUS_LABELS;
  protected readonly statusClasses = ROUTE_STATUS_CLASSES;

  protected readonly wide = toSignal(
    inject(BreakpointObserver)
      .observe(EDIT_ROUTES_QUERY)
      .pipe(map((state) => state.matches)),
    { initialValue: false },
  );
  protected readonly start = signal<RouteStart | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly creating = signal(false);
  private readonly editorOpened = signal(false);

  protected readonly isNew = computed(() => !this.id());

  protected readonly routeResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.routesService.getRoute({ id: params }),
  });

  protected readonly route = computed(() =>
    this.routeResource.hasValue() ? this.routeResource.value() : undefined,
  );
  protected readonly notFound = computed(() => isProblem(this.routeResource.error(), 404));
  protected readonly routeError = computed(() => problemMessage(this.routeResource.error()));

  private readonly newDirection = computed(() => directionFromParam(this.sentido()));
  private readonly newLine = computed(() => {
    const lineId = this.linea();
    return lineId ? (this.lines.lines().find((line) => line.id === lineId) ?? null) : null;
  });
  protected readonly invalidNew = computed(
    () =>
      this.isNew() &&
      (this.newDirection() === null || (!this.lines.isLoading() && this.newLine() === null)),
  );

  protected readonly target = computed<RouteTarget | null>(
    () => {
      const route = this.route();
      if (route) {
        return { lineId: route.lineId, lineCode: route.lineCode, direction: route.direction };
      }
      const line = this.newLine();
      const direction = this.newDirection();
      return this.isNew() && line && direction
        ? { lineId: line.id, lineCode: line.code, direction }
        : null;
    },
    {
      equal: (a, b) =>
        a?.lineId === b?.lineId && a?.direction === b?.direction && a?.lineCode === b?.lineCode,
    },
  );

  private readonly mapShown = computed(
    () =>
      !this.notFound() &&
      !this.invalidNew() &&
      this.routeResource.status() !== 'error' &&
      this.target() !== null,
  );
  protected readonly adapter = linkedSignal<boolean, MapAdapter | null>({
    source: this.mapShown,
    computation: () => null,
  });
  protected readonly routeMap = linkedSignal<boolean, RouteMap | null>({
    source: this.mapShown,
    computation: () => null,
  });

  protected readonly contextResource = rxResource({
    params: () => {
      const target = this.target();
      return target
        ? { lineId: target.lineId, direction: target.direction, routeId: this.id() ?? null }
        : undefined;
    },
    stream: ({ params }) => this.loadContext(params.lineId, params.direction, params.routeId),
  });

  protected readonly context = computed(() =>
    this.contextResource.hasValue() ? this.contextResource.value() : undefined,
  );
  protected readonly contextError = computed(() => problemMessage(this.contextResource.error()));

  protected readonly editorKey = computed(() => [this.id() ?? 'nueva']);
  private readonly editable = computed(() => this.isNew() || this.route()?.status === 'Draft');
  protected readonly showEditor = computed(
    () => this.editable() && (this.wide() || this.editorOpened()),
  );

  constructor() {
    let shownId: string | undefined | null = null;
    effect(() => {
      const id = this.id();
      if (shownId === null) {
        shownId = id;
      } else if (id !== shownId) {
        shownId = id;
        untracked(() => {
          this.notice.set(null);
          this.error.set(null);
          this.start.set(null);
        });
      }
    });
    let noticeNavigationId: number | null = null;
    effect(() => {
      const navigation = this.router.lastSuccessfulNavigation();
      const notice: unknown = navigation?.extras.state?.['notice'];
      if (navigation && typeof notice === 'string' && navigation.id !== noticeNavigationId) {
        noticeNavigationId = navigation.id;
        untracked(() => this.notice.set(notice));
      }
    });
    effect(() => {
      if (this.editable() && this.wide() && this.context()) {
        untracked(() => this.editorOpened.set(true));
      }
    });
    effect(() => {
      const routeMap = this.routeMap();
      const context = this.context();
      if (!routeMap || !context) {
        return;
      }
      const route = this.route();
      routeMap.showZones(context.zones);
      routeMap.showOpposite(context.opposite ? routeLine(context.opposite) : null);
      routeMap.showReference(
        this.editable() && context.reference ? routeLine(context.reference) : null,
      );
      if (this.showEditor()) {
        routeMap.showRoute(null);
      } else {
        routeMap.showRoute(route ? routeLine(route) : null);
        routeMap.showLandmarks(route ? routeLandmarks(route) : []);
      }
      const key = route?.id ?? 'nueva';
      if (key !== this.fittedKey) {
        const lines = route
          ? [routeLine(route)]
          : context.opposite
            ? [routeLine(context.opposite)]
            : context.zones.map(zoneRing);
        untracked(() => {
          if (routeMap.fit(lines)) {
            this.fittedKey = key;
          }
        });
      }
    });
  }

  hasPendingChanges(): boolean {
    return this.editor()?.hasPendingChanges() ?? false;
  }

  protected onMapReady(adapter: MapAdapter): void {
    this.fittedKey = null;
    this.adapter.set(adapter);
    this.routeMap.set(new RouteMap(adapter));
  }

  protected onCreated(route: RouteResponse): void {
    void this.router.navigate([ROUTES_PATH, route.id], {
      replaceUrl: true,
      state: { notice: CREATED_ROUTE_NOTICE },
    });
  }

  protected onPublished(result: PublishRouteResponse): void {
    this.routeResource.set(result.route);
    this.notice.set(`Versión ${result.route.version} publicada. ${ROUTE_PASSENGER_NOTICE}`);
  }

  protected onDeleted(): void {
    void this.router.navigate([ROUTES_PATH]);
  }

  protected async openDraft(target: RouteTarget): Promise<void> {
    this.error.set(
      await openExistingDraft(this.routesService, this.router, target.lineId, target.direction),
    );
  }

  protected async createDraft(route: RouteResponse): Promise<void> {
    this.error.set(null);
    this.creating.set(true);
    try {
      this.error.set(await createDraftFrom(this.routesService, this.router, route));
    } finally {
      this.creating.set(false);
    }
  }

  private loadContext(
    lineId: string,
    direction: Direction,
    routeId: string | null,
  ): Observable<RouteContext> {
    return forkJoin({
      summaries: fetchAllPages((page) =>
        this.routesService.listRoutes({ lineId, page, pageSize: MAX_PAGE_SIZE }),
      ),
      zones: fetchAllPages((page) =>
        this.zonesService.listZones({ status: 'Active', page, pageSize: MAX_PAGE_SIZE }),
      ),
    }).pipe(
      switchMap(({ summaries, zones }) => {
        const opposite = preferred(summaries, oppositeDirection(direction));
        const same = summaries.filter((route) => route.direction === direction);
        const published = same.find((route) => route.status === 'Published');
        const reference = published && published.id !== routeId ? published : undefined;
        const draft = same.find((route) => route.status === 'Draft' && route.id !== routeId);
        return forkJoin({
          opposite: opposite ? this.routesService.getRoute({ id: opposite.id }) : of(null),
          reference: reference ? this.routesService.getRoute({ id: reference.id }) : of(null),
        }).pipe(
          map((routes): RouteContext => ({
            zones,
            opposite: routes.opposite,
            reference: routes.reference,
            hadPublished: same.some((route) => route.publishedAt !== null),
            draftId: draft?.id ?? null,
            publishedVersion: published && published.id !== routeId ? published.version : null,
          })),
        );
      }),
    );
  }
}
