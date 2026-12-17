import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  linkedSignal,
  signal,
  untracked,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { Direction } from '../../../api/models/direction';
import { RouteSummaryResponse } from '../../../api/models/route-summary-response';
import { RoutesService } from '../../../api/services/routes.service';
import { LineSelectionStore } from '../../../core/lines/line-selection.store';
import { DIRECTION_LABELS } from '../../../shared/format/direction';
import { formatKm } from '../../../shared/format/distance';
import { problemMessage } from '../../../shared/forms/problem-details';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { MapView } from '../../../shared/map/map-view';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../../shared/paging/all-pages';
import { EmptyState } from '../../../shared/ui/empty-state';
import { createDraftFrom, ROUTES_PATH } from './route-drafts';
import { routeLine } from './route-edit-model';
import {
  DIRECTION_NAMES,
  DIRECTIONS,
  landmarkCountLabel,
  publishedLabel,
  ROUTE_STATUS_CLASSES,
  ROUTE_STATUS_LABELS,
} from './route-labels';
import { RouteMap } from './route-map';

interface DirectionCard {
  direction: Direction;
  title: string;
  published: RouteSummaryResponse | undefined;
  draft: RouteSummaryResponse | undefined;
}

@Component({
  selector: 'app-route-overview',
  imports: [RouterLink, MapView, EmptyState],
  template: `
    <div class="flex flex-col gap-4">
      @if (lines.hasError()) {
        <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
          <span class="grow">No se pudieron cargar las líneas de la central.</span>
          <button type="button" class="btn btn-secondary" (click)="lines.reload()">
            Reintentar
          </button>
        </div>
      } @else if (!lines.isLoading() && lines.lines().length === 0) {
        <section class="card">
          <app-empty-state
            icon="route"
            heading="La central aún no tiene líneas"
            description="Registre una línea: después podrá dibujar o importar su recorrido de ida y de vuelta aquí."
          >
            <a class="btn btn-primary" routerLink="/configuracion/primeros-pasos"
              >Ir a primeros pasos</a
            >
          </app-empty-state>
        </section>
      } @else if (!lines.isLoading() && !lineId()) {
        <section class="card flex flex-col gap-2 p-5">
          <h2 class="text-lg font-bold">Elija una línea</h2>
          <p class="text-sm text-muted">
            Elija una línea en el selector de arriba para ver sus recorridos.
          </p>
        </section>
      } @else {
        <p class="text-sm text-muted">
          @if (line(); as current) {
            Línea {{ current.code }} · {{ current.name }}.
          }
          Cada sentido tiene una ruta publicada; los cambios se hacen en un borrador que se publica
          como una versión nueva.
        </p>

        <div aria-live="polite">
          @if (error(); as message) {
            <p class="alert-danger" role="alert">{{ message }}</p>
          }
        </div>

        @if (routesResource.status() === 'error') {
          <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
            <span class="grow">{{ loadError() }}</span>
            <button type="button" class="btn btn-secondary" (click)="routesResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (routes(); as list) {
          <div class="flex flex-wrap gap-4">
            @for (card of cards(); track card.direction) {
              <article
                class="card flex min-w-0 flex-1 basis-72 flex-col gap-1 p-4"
                [attr.aria-labelledby]="'sentido-' + card.direction"
                [attr.data-direction]="card.direction"
              >
                <h2 class="text-base font-bold" [id]="'sentido-' + card.direction">
                  {{ card.title }}
                </h2>
                @if (card.published; as published) {
                  <p class="text-sm font-semibold">Versión {{ published.version }} publicada</p>
                  <p class="text-sm text-muted">
                    {{ km(published.lengthM) }} · {{ landmarkCount(published.landmarkCount) }}
                  </p>
                  <p class="text-sm text-muted">
                    {{ publication(published) }}
                  </p>
                } @else {
                  <p class="text-sm text-muted">
                    Sin recorrido publicado: los choferes no pueden iniciar turno en la
                    {{ directionName(card.direction) }}.
                  </p>
                }
                @if (card.draft; as draft) {
                  <p class="text-sm">Borrador: versión {{ draft.version }}</p>
                }
                <div class="mt-1 flex flex-wrap gap-2">
                  @if (card.draft; as draft) {
                    <a class="btn btn-primary btn-sm" [routerLink]="[routesPath, draft.id]"
                      >Continuar borrador</a
                    >
                  } @else if (card.published; as published) {
                    <button
                      type="button"
                      class="btn btn-primary btn-sm"
                      [disabled]="creating() !== null"
                      [attr.aria-label]="'Nueva versión de la ' + directionName(card.direction)"
                      (click)="newVersion(published)"
                    >
                      {{ creating() === card.direction ? 'Creando…' : 'Nueva versión' }}
                    </button>
                  } @else {
                    <a
                      class="btn btn-primary btn-sm"
                      [routerLink]="[routesPath, 'nueva']"
                      [queryParams]="{ linea: lineId(), sentido: directionName(card.direction) }"
                      >Crear la {{ directionName(card.direction) }}</a
                    >
                  }
                  @if (card.published; as published) {
                    <a
                      class="btn btn-secondary btn-sm"
                      [routerLink]="[routesPath, published.id]"
                      [attr.aria-label]="'Ver la ' + directionName(card.direction) + ' publicada'"
                      >Ver</a
                    >
                  }
                </div>
              </article>
            }
          </div>

          <div
            class="relative h-[45dvh] min-h-[320px] overflow-hidden rounded-card border border-border"
          >
            <app-map-view
              class="absolute inset-0"
              label="Mapa de los recorridos publicados"
              (ready)="onMapReady($event)"
            />
          </div>

          <section class="card flex flex-col" aria-labelledby="historial-recorridos">
            <h2 id="historial-recorridos" class="border-b border-divider p-4 text-base font-bold">
              Historial
            </h2>
            @if (list.length === 0) {
              <app-empty-state
                icon="route"
                [heading]="emptyHeading()"
                description="Cree la ida y la vuelta: dibújelas en el mapa, impórtelas de un archivo GPX, KML o GeoJSON, o invierta la del otro sentido."
              />
            } @else {
              <div class="overflow-x-auto">
                <table class="data-table min-w-[760px]">
                  <caption class="sr-only">
                    Versiones de los recorridos
                  </caption>
                  <thead>
                    <tr>
                      <th scope="col">Versión</th>
                      <th scope="col">Sentido</th>
                      <th scope="col">Estado</th>
                      <th scope="col">Largo</th>
                      <th scope="col">Puntos</th>
                      <th scope="col">Publicación</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (route of history(); track route.id) {
                      <tr class="hover:bg-background" [attr.data-route]="route.id">
                        <th scope="row" class="font-semibold">
                          <a
                            class="text-primary underline-offset-2 hover:underline"
                            [routerLink]="[routesPath, route.id]"
                            [attr.aria-label]="
                              'Versión ' +
                              route.version +
                              ' de la ' +
                              directionName(route.direction) +
                              ', ver detalle'
                            "
                            >v{{ route.version }}</a
                          >
                        </th>
                        <td>{{ directionLabels[route.direction] }}</td>
                        <td>
                          <span class="chip" [class]="statusClasses[route.status]">{{
                            statusLabels[route.status]
                          }}</span>
                        </td>
                        <td>{{ km(route.lengthM) }}</td>
                        <td>{{ route.landmarkCount }}</td>
                        <td [class.text-muted]="!route.publishedAt">{{ publication(route) }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          </section>
        } @else {
          <p class="text-sm text-muted" role="status">Cargando recorridos…</p>
        }
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RouteOverview {
  private readonly routesService = inject(RoutesService);
  private readonly router = inject(Router);
  protected readonly lines = inject(LineSelectionStore);
  private fittedKey: string | null = null;

  protected readonly routesPath = ROUTES_PATH;
  protected readonly directionLabels = DIRECTION_LABELS;
  protected readonly statusLabels = ROUTE_STATUS_LABELS;
  protected readonly statusClasses = ROUTE_STATUS_CLASSES;
  protected readonly km = formatKm;
  protected readonly landmarkCount = landmarkCountLabel;

  protected readonly lineId = computed(() => this.lines.selectedLineId());
  protected readonly line = computed(() => this.lines.selectedLine());
  protected readonly error = signal<string | null>(null);
  protected readonly creating = signal<Direction | null>(null);

  protected readonly routesResource = rxResource({
    params: () => this.lineId() ?? undefined,
    stream: ({ params }) =>
      fetchAllPages((page) =>
        this.routesService.listRoutes({ lineId: params, page, pageSize: MAX_PAGE_SIZE }),
      ),
  });

  protected readonly routes = computed(() =>
    this.routesResource.hasValue() ? this.routesResource.value() : undefined,
  );
  protected readonly loadError = computed(() => problemMessage(this.routesResource.error()));
  protected readonly history = computed(() =>
    [...(this.routes() ?? [])].sort(
      (a, b) =>
        DIRECTIONS.indexOf(a.direction) - DIRECTIONS.indexOf(b.direction) || b.version - a.version,
    ),
  );
  protected readonly cards = computed<DirectionCard[]>(() =>
    DIRECTIONS.map((direction) => {
      const routes = (this.routes() ?? []).filter((route) => route.direction === direction);
      return {
        direction,
        title: DIRECTION_LABELS[direction],
        published: routes.find((route) => route.status === 'Published'),
        draft: routes.find((route) => route.status === 'Draft'),
      };
    }),
  );
  protected readonly emptyHeading = computed(() => {
    const code = this.line()?.code;
    return code ? `Aún no hay recorridos en la línea ${code}` : 'Aún no hay recorridos';
  });

  private readonly mapShown = computed(() => {
    const lines = this.lines;
    const linesReady =
      !lines.hasError() && (lines.isLoading() || (lines.lines().length > 0 && !!this.lineId()));
    return linesReady && this.routesResource.status() !== 'error' && this.routes() !== undefined;
  });
  private readonly routeMap = linkedSignal<boolean, RouteMap | null>({
    source: this.mapShown,
    computation: () => null,
  });

  private readonly publishedIds = computed(
    () =>
      this.cards()
        .map((card) => card.published?.id)
        .filter((id): id is string => !!id),
    { equal: (a, b) => a.join() === b.join() },
  );

  private readonly publishedResource = rxResource({
    params: () => (this.routes() ? this.publishedIds() : undefined),
    stream: ({ params }) =>
      params.length > 0
        ? forkJoin(params.map((id) => this.routesService.getRoute({ id })))
        : of([]),
  });

  constructor() {
    effect(() => {
      const routeMap = this.routeMap();
      if (!routeMap) {
        return;
      }
      const published = this.publishedResource.hasValue() ? this.publishedResource.value() : [];
      const lines = published.map((route) => ({
        direction: route.direction,
        coordinates: routeLine(route),
      }));
      routeMap.showRoutes(lines);
      const key = published.map((route) => route.id).join();
      if (lines.length > 0 && key !== this.fittedKey) {
        this.fittedKey = key;
        untracked(() => routeMap.fit(lines.map((line) => line.coordinates)));
      }
    });
  }

  protected directionName(direction: Direction): string {
    return DIRECTION_NAMES[direction];
  }

  protected publication(route: RouteSummaryResponse): string {
    return publishedLabel(route.publishedAt, route.publishedByName);
  }

  protected onMapReady(adapter: MapAdapter): void {
    this.fittedKey = null;
    this.routeMap.set(new RouteMap(adapter));
  }

  protected async newVersion(published: RouteSummaryResponse): Promise<void> {
    this.error.set(null);
    this.creating.set(published.direction);
    try {
      const failure = await createDraftFrom(this.routesService, this.router, published);
      if (failure) {
        this.error.set(failure);
        this.routesResource.reload();
      }
    } finally {
      this.creating.set(null);
    }
  }
}
