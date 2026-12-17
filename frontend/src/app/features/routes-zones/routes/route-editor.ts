import { Dialog } from '@angular/cdk/dialog';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  Injector,
  input,
  OnInit,
  output,
  signal,
  untracked,
} from '@angular/core';
import { firstValueFrom, Subscription } from 'rxjs';
import { Direction } from '../../../api/models/direction';
import { PublishRouteResponse } from '../../../api/models/publish-route-response';
import { RouteResponse } from '../../../api/models/route-response';
import { RoutesService } from '../../../api/services/routes.service';
import { formatKm } from '../../../shared/format/distance';
import { EditConflict, mergeEdits } from '../../../shared/forms/concurrency';
import { PendingChanges } from '../../../shared/forms/pending-changes.guard';
import { isProblem, problemMessage, readProblem } from '../../../shared/forms/problem-details';
import { lineLengthM } from '../../../shared/geo/geo-measure';
import { DrawController, DrawGeometry, toLngLat } from '../../../shared/map/drawing';
import { LngLat } from '../../../shared/map/geojson';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { confirmAction } from '../../../shared/ui/confirm-dialog';
import { ConflictNotice } from '../../../shared/ui/conflict-notice';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import { ImportedTrip, ImportTripData, ImportTripDialog } from './import-trip-dialog';
import { RouteStart } from './new-route-start';
import { PublishRouteData, PublishRouteDialog } from './publish-route-dialog';
import {
  addLandmark,
  checkRoute,
  EMPTY_ROUTE_MODEL,
  hasBlockingIssues,
  LANDMARK_NAME_MAX_LENGTH,
  MAX_LANDMARKS,
  moveLandmark,
  parseLandmarks,
  parseLine,
  relocateLandmark,
  removeLandmark,
  renameLandmark,
  reversedRoute,
  RouteEditModel,
  routeEditModel,
  RouteLandmarkDraft,
  RouteServerErrors,
  routeServerErrors,
  sameRouteModel,
  serializeLandmarks,
  serializeLine,
  toCreateRequest,
  toUpdateRequest,
} from './route-edit-model';
import { ImportedLine, RouteFileImport } from './route-file-import';
import { DIRECTION_NAMES } from './route-labels';
import { RouteMap } from './route-map';

type DrawState = 'loading' | 'ready' | 'failed';

export function isGone(error: unknown): boolean {
  return isProblem(error, 409, 'conflict') || isProblem(error, 404);
}

interface Placing {
  index: number | null;
}

export const SAVED_ROUTE_NOTICE = 'Borrador guardado.';
export const READ_ONLY_ROUTE_NOTICE =
  'Para editar el recorrido use una computadora. Sus cambios se conservan: agrande la ventana para seguir editando y guardar.';
export const ROUTE_DRAW_UNAVAILABLE_NOTICE =
  'El dibujo en el mapa no está disponible. El recorrido importado queda listo para guardar, pero no se puede ajustar en el mapa hasta que se cargue el dibujo.';
export const ROUTE_LOAD_FAILED_MESSAGE =
  'No se pudo mostrar el recorrido en el mapa para editarlo. Puede guardarlo igual y el servidor lo revisará, o dibujar uno nuevo.';
export const REDRAW_ROUTE_MESSAGE =
  '¿Borrar el recorrido para dibujarlo de nuevo? Los puntos de referencia se conservan.';
export const DISCARD_ROUTE_MESSAGE =
  '¿Descartar los cambios sin guardar? El recorrido y los puntos de referencia vuelven a como estaban.';
export const IMPORTED_ROUTE_NOTICE = 'Revíselo en el mapa y guarde el borrador.';
const MARKED_ERRORS_MESSAGE = 'Revise el recorrido y los puntos de referencia marcados.';
const DRAW_INSTRUCTIONS =
  'Haga clic en el mapa para marcar cada punto del recorrido siguiendo las calles, desde el inicio hasta el final, y haga doble clic en el último para terminar.';
const EDIT_INSTRUCTIONS =
  'Arrastre los puntos para ajustar el recorrido. Arrastre el punto medio de un tramo para agregar un punto y haga clic derecho sobre un punto para quitarlo.';
const FIT_PADDING = 48;

@Component({
  selector: 'app-route-editor',
  imports: [ConflictNotice, RouteFileImport],
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
  template: `
    <div class="flex flex-col gap-4 p-4">
      <h2 class="text-lg font-bold">
        {{
          record()
            ? 'Borrador de la ' + directionName()
            : 'Nuevo recorrido de la ' + directionName()
        }}
      </h2>
      <div aria-live="polite">
        @if (readOnly()) {
          <p class="alert-warning" role="status">{{ readOnlyNotice }}</p>
        }
      </div>

      <fieldset class="flex min-w-0 flex-col gap-5" [disabled]="readOnly() || busy()">
        <section class="flex flex-col gap-2" aria-labelledby="recorrido-titulo">
          <h3 id="recorrido-titulo" class="field-label">Recorrido</h3>
          @switch (drawState()) {
            @case ('loading') {
              <p class="text-sm text-muted" role="status">Preparando el dibujo…</p>
            }
            @case ('failed') {
              <div class="alert-danger flex flex-col items-start gap-2" role="alert">
                <p>No se pudo cargar el editor del mapa. Revise su conexión e intente de nuevo.</p>
                <button type="button" class="btn btn-secondary btn-sm" (click)="startDrawing()">
                  Reintentar
                </button>
              </div>
            }
            @default {
              <p class="text-[13px] text-muted">{{ instructions() }}</p>
            }
          }
          @if (drawUnavailable()) {
            <p class="alert-warning" role="status">{{ drawUnavailableNotice }}</p>
          }
          @if (loadFailed()) {
            <p class="alert-danger" role="alert">{{ loadFailedMessage }}</p>
          }
          @if (measure(); as text) {
            <p class="text-sm font-medium" data-testid="route-measure">{{ text }}</p>
          }
          <div class="flex flex-wrap items-start gap-2">
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="drawState() !== 'ready' || !line() || placing() !== null"
              (click)="redraw()"
            >
              Redibujar
            </button>
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="!line() || placing() !== null"
              (click)="invert()"
            >
              Invertir
            </button>
            <app-route-file-import
              label="Importar archivo"
              [disabled]="readOnly() || busy()"
              (imported)="onFileImported($event)"
            />
            @if (canImportTrip()) {
              <button type="button" class="btn btn-secondary btn-sm" (click)="importTrip()">
                Importar desde una vuelta
              </button>
            }
          </div>

          <div aria-live="polite" class="flex flex-col gap-2">
            @if (lineNotice(); as message) {
              <p class="alert-info" role="status">{{ message }}</p>
            }
            @if (importWarnings().length > 0) {
              <div class="alert-warning" role="status">
                @for (warning of importWarnings(); track $index) {
                  <p>{{ warning }}</p>
                }
              </div>
            }
            @if (geometryErrors().length > 0) {
              <div class="alert-danger" role="alert" data-testid="route-errors">
                @for (message of geometryErrors(); track $index) {
                  <p>{{ message }}</p>
                }
              </div>
            }
            @if (check().geometryWarnings.length > 0) {
              <div class="alert-warning" role="status" data-testid="route-warnings">
                @for (message of check().geometryWarnings; track $index) {
                  <p>{{ message }}</p>
                }
              </div>
            }
          </div>
        </section>

        <section class="flex flex-col gap-2" aria-labelledby="puntos-titulo">
          <h3 id="puntos-titulo" class="field-label">
            Puntos de referencia ({{ landmarks().length }})
          </h3>
          <p class="text-[13px] text-muted">
            Paradas o lugares conocidos que el pasajero ve en la app, en el orden del recorrido
            (como máximo {{ maxLandmarks }}, a 150 m o menos del recorrido).
          </p>

          @if (landmarks().length > 0) {
            <ol class="flex flex-col gap-2">
              @for (row of rows(); track $index) {
                <li
                  class="flex flex-col gap-2 rounded-control border p-2"
                  [class.border-border]="!row.error"
                  [class.border-danger]="!!row.error"
                  data-landmark-row
                >
                  <div class="flex items-center gap-2">
                    <span class="w-6 shrink-0 text-sm font-semibold">{{ $index + 1 }}.</span>
                    <input
                      class="field-input min-w-0 grow"
                      [id]="'punto-nombre-' + $index"
                      [value]="row.name"
                      [attr.maxlength]="nameMaxLength"
                      [attr.aria-label]="'Nombre del punto ' + ($index + 1)"
                      [attr.aria-invalid]="!!row.error"
                      (input)="rename($index, $event)"
                    />
                  </div>
                  @if (row.error; as message) {
                    <p class="field-error">{{ message }}</p>
                  }
                  @if (row.warning; as message) {
                    <p class="text-[13px] text-warning">{{ message }}</p>
                  }
                  @if (placing()?.index === $index) {
                    <p class="text-[13px] font-medium text-primary" role="status">
                      Haga clic en el mapa donde está este punto.
                    </p>
                  }
                  <div class="flex flex-wrap gap-1">
                    <button
                      type="button"
                      class="btn btn-secondary btn-sm"
                      [disabled]="placing() !== null"
                      [attr.aria-label]="'Volver a ubicar el punto ' + ($index + 1)"
                      (click)="startPlacing($index)"
                    >
                      Volver a ubicar
                    </button>
                    <button
                      type="button"
                      class="btn btn-secondary btn-sm"
                      [disabled]="$first || placing() !== null"
                      [attr.aria-label]="'Subir el punto ' + ($index + 1)"
                      (click)="move($index, -1)"
                    >
                      Subir
                    </button>
                    <button
                      type="button"
                      class="btn btn-secondary btn-sm"
                      [disabled]="$last || placing() !== null"
                      [attr.aria-label]="'Bajar el punto ' + ($index + 1)"
                      (click)="move($index, 1)"
                    >
                      Bajar
                    </button>
                    <button
                      type="button"
                      class="btn btn-secondary btn-sm text-danger"
                      [attr.aria-label]="'Quitar el punto ' + ($index + 1)"
                      (click)="remove($index)"
                    >
                      Quitar
                    </button>
                  </div>
                </li>
              }
            </ol>
          }

          <div aria-live="polite">
            @if (placing()?.index === null) {
              <p class="alert-info" role="status">
                Haga clic en el mapa donde está el punto de referencia nuevo. Se agrega en su lugar
                del recorrido.
              </p>
            }
          </div>
          <div class="flex flex-wrap gap-2">
            @if (placing() !== null) {
              <button type="button" class="btn btn-secondary btn-sm" (click)="stopPlacing()">
                Cancelar la ubicación
              </button>
            } @else {
              <button
                type="button"
                class="btn btn-secondary btn-sm"
                [disabled]="!line() || landmarks().length >= maxLandmarks"
                (click)="startPlacing(null)"
              >
                Agregar punto de referencia
              </button>
            }
          </div>
          @if (landmarkErrors().length > 0) {
            <div class="alert-danger" role="alert">
              @for (message of landmarkErrors(); track $index) {
                <p>{{ message }}</p>
              }
            </div>
          }
        </section>
      </fieldset>

      @if (serverWarnings().length > 0) {
        <div class="alert-warning flex flex-col gap-1" role="status">
          <p class="font-semibold">Advertencias</p>
          <ul class="list-disc pl-5">
            @for (warning of serverWarnings(); track warning.code + warning.message) {
              <li>{{ warning.message }}</li>
            }
          </ul>
        </div>
      }

      <div class="flex flex-col gap-2" aria-live="polite">
        @if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
        @if (gone(); as message) {
          <div class="alert-warning flex flex-col items-start gap-2" role="alert">
            <p>{{ message }}</p>
            <button type="button" class="btn btn-secondary btn-sm" (click)="reloadGone()">
              Volver a cargar
            </button>
          </div>
        }
        @if (draftExists(); as message) {
          <div class="alert-warning flex flex-col items-start gap-2" role="alert">
            <p>{{ message }}</p>
            <button type="button" class="btn btn-secondary btn-sm" (click)="openDraft.emit()">
              Abrir el borrador existente
            </button>
          </div>
        }
        <app-conflict-notice
          [message]="conflict.message()"
          [notice]="conflict.notice()"
          [reloading]="conflict.reloading()"
          (reload)="reloadAfterConflict()"
        />
        @if (formErrors().length > 0) {
          <div class="alert-danger" role="alert" data-testid="form-errors">
            @for (message of formErrors(); track $index) {
              <p>{{ message }}</p>
            }
          </div>
        }
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <button
          type="button"
          class="btn btn-primary"
          [disabled]="readOnly() || busy()"
          (click)="save()"
        >
          {{ saving() ? 'Guardando…' : 'Guardar borrador' }}
        </button>
        @if (record()) {
          <button
            type="button"
            class="btn btn-secondary"
            [disabled]="readOnly() || busy() || pending()"
            [attr.aria-describedby]="pending() ? 'publicar-recorrido-ayuda' : null"
            (click)="publish()"
          >
            Publicar
          </button>
          <button
            type="button"
            class="btn btn-secondary text-danger"
            [disabled]="readOnly() || busy()"
            (click)="deleteDraft()"
          >
            Eliminar borrador
          </button>
        }
        @if (pending()) {
          <button
            type="button"
            class="btn btn-secondary"
            [disabled]="busy()"
            (click)="discardChanges()"
          >
            Descartar cambios
          </button>
        }
        @if (record() && pending()) {
          <p id="publicar-recorrido-ayuda" class="w-full text-sm text-muted">
            Guarde los cambios antes de publicar
          </p>
        }
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RouteEditor implements OnInit, PendingChanges {
  private readonly routesService = inject(RoutesService);
  private readonly dialog = inject(Dialog);
  private readonly injector = inject(Injector);
  private controller: DrawController | null = null;
  private changesSubscription: Subscription | null = null;
  private stopMapClick: (() => void) | null = null;
  private drawnGeometry = '';
  private destroyed = false;

  readonly route = input<RouteResponse | null>(null);
  readonly lineId = input.required<string>();
  readonly direction = input.required<Direction>();
  readonly lineCode = input('');
  readonly adapter = input.required<MapAdapter>();
  readonly routeMap = input.required<RouteMap>();
  readonly start = input<RouteStart | null>(null);
  readonly readOnly = input(false);
  readonly canImportTrip = input(false);
  readonly previousVersion = input<number | null>(null);
  readonly created = output<RouteResponse>();
  readonly published = output<PublishRouteResponse>();
  readonly deleted = output<void>();
  readonly reloadRequested = output<void>();
  readonly openDraft = output<void>();

  protected readonly readOnlyNotice = READ_ONLY_ROUTE_NOTICE;
  protected readonly drawUnavailableNotice = ROUTE_DRAW_UNAVAILABLE_NOTICE;
  protected readonly loadFailedMessage = ROUTE_LOAD_FAILED_MESSAGE;
  protected readonly maxLandmarks = MAX_LANDMARKS;
  protected readonly nameMaxLength = LANDMARK_NAME_MAX_LENGTH;

  protected readonly model = signal<RouteEditModel>(EMPTY_ROUTE_MODEL);
  protected readonly conflict = new EditConflict<RouteResponse, RouteEditModel>(
    null,
    this.model,
    routeEditModel,
    (id) => firstValueFrom(this.routesService.getRoute({ id })),
    mergeEdits,
  );
  protected readonly record = this.conflict.record.asReadonly();
  protected readonly drawState = signal<DrawState>('loading');
  protected readonly loadFailed = signal(false);
  protected readonly placing = signal<Placing | null>(null);
  protected readonly saving = signal(false);
  private readonly working = signal(false);
  private readonly discarded = signal(false);
  protected readonly saveAttempted = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly lineNotice = signal<string | null>(null);
  protected readonly importWarnings = signal<string[]>([]);
  protected readonly gone = signal<string | null>(null);
  protected readonly draftExists = signal<string | null>(null);
  protected readonly formErrors = signal<string[]>([]);
  private readonly serverErrors = signal<RouteServerErrors | null>(null);

  protected readonly directionName = computed(() => DIRECTION_NAMES[this.direction()]);
  protected readonly line = computed(() => parseLine(this.model().geometry));
  protected readonly landmarks = computed(() => parseLandmarks(this.model().landmarks));
  protected readonly check = computed(() => checkRoute(this.line(), this.landmarks()));
  protected readonly serverWarnings = computed(() => this.record()?.warnings ?? []);
  protected readonly measure = computed(() => {
    const line = this.line();
    if (!line || line.length < 2) {
      return null;
    }
    return `Largo aproximado: ${formatKm(lineLengthM(line))} · ${line.length} puntos`;
  });
  protected readonly instructions = computed(() =>
    this.line() ? EDIT_INSTRUCTIONS : DRAW_INSTRUCTIONS,
  );
  protected readonly drawUnavailable = computed(
    () => this.drawState() === 'failed' && this.line() !== null,
  );
  protected readonly geometryErrors = computed(() => {
    const server = this.serverErrors();
    const local = this.saveAttempted() ? this.check().geometryErrors : [];
    return [
      ...local,
      ...(server?.geometry ?? []),
      ...(server?.vertices.map((vertex) => vertex.message) ?? []),
    ];
  });
  protected readonly landmarkErrors = computed(() => [
    ...this.check().landmarkErrors,
    ...(this.serverErrors()?.landmarks ?? []),
  ]);
  protected readonly rows = computed(() => {
    const check = this.check();
    const server = this.serverErrors()?.rows ?? {};
    const attempted = this.saveAttempted();
    return this.landmarks().map((landmark, index) => ({
      name: landmark.name,
      error: server[index]?.join(' ') ?? (attempted ? (check.rowErrors[index] ?? null) : null),
      warning: check.rowWarnings[index] ?? null,
    }));
  });
  private readonly flaggedRows = computed(
    () =>
      new Set(
        this.rows()
          .map((row, index) => (row.error || row.warning ? index : -1))
          .filter((index) => index >= 0),
      ),
  );
  private readonly highlightedVertex = computed<LngLat | null>(() => {
    const vertex = this.serverErrors()?.vertices.find((item) => item.position)?.position;
    if (vertex) {
      return vertex;
    }
    const jumpIndex = this.check().jumpIndex;
    return jumpIndex !== null ? (this.line()?.[jumpIndex] ?? null) : null;
  });
  protected readonly pending = computed(
    () => !this.discarded() && !sameRouteModel(this.model(), this.conflict.baseline()),
  );
  private readonly frozen = computed(
    () => this.readOnly() || this.placing() !== null || (this.saving() && !this.record()),
  );
  protected readonly busy = computed(
    () => this.saving() || this.working() || this.conflict.reloading(),
  );

  constructor() {
    effect(() => {
      const frozen = this.frozen();
      if (this.drawState() === 'ready') {
        untracked(() => this.applyDrawMode(frozen));
      }
    });
    effect(() => {
      if (this.readOnly()) {
        untracked(() => this.stopPlacing());
      }
    });
    effect(() => {
      const vertex = this.highlightedVertex();
      if (this.drawState() === 'ready') {
        untracked(() => this.controller?.highlight(vertex));
      }
    });
    effect(() => {
      this.routeMap().showLandmarks(this.landmarks(), this.flaggedRows());
    });
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.stopMapClick?.();
      this.changesSubscription?.unsubscribe();
      this.controller?.destroy();
      this.controller = null;
    });
  }

  ngOnInit(): void {
    const route = this.route();
    const start = this.start();
    if (route) {
      this.conflict.reset(route);
    } else if (start) {
      this.model.set({
        geometry: serializeLine(start.coordinates),
        landmarks: serializeLandmarks(start.landmarks),
      });
      this.importWarnings.set(start.warnings);
      if (start.coordinates) {
        this.fit(start.coordinates);
      }
    }
    void this.startDrawing();
  }

  hasPendingChanges(): boolean {
    return this.pending();
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.pending()) {
      event.preventDefault();
    }
  }

  protected async startDrawing(): Promise<void> {
    this.drawState.set('loading');
    try {
      const controller = await this.adapter().startDrawing({});
      if (this.destroyed) {
        controller.destroy();
        return;
      }
      this.controller = controller;
      this.changesSubscription = controller.changes.subscribe((geometries) =>
        this.onDrawn(geometries),
      );
      this.syncDrawing(true);
      this.drawState.set('ready');
    } catch {
      if (!this.destroyed) {
        this.drawState.set('failed');
      }
    }
  }

  protected redraw(): void {
    this.stopPlacing();
    if (!window.confirm(REDRAW_ROUTE_MESSAGE)) {
      return;
    }
    this.lineNotice.set(null);
    this.importWarnings.set([]);
    this.setGeometry(null);
    this.syncDrawing(true);
  }

  protected invert(): void {
    this.stopPlacing();
    const line = this.line();
    if (!line) {
      return;
    }
    const reversed = reversedRoute(line, this.landmarks());
    this.setGeometry(reversed.line);
    this.setLandmarks(reversed.landmarks);
    this.syncDrawing(true);
    this.lineNotice.set(
      'Se invirtió el recorrido y el orden de los puntos de referencia. ' + IMPORTED_ROUTE_NOTICE,
    );
  }

  protected onFileImported(imported: ImportedLine): void {
    this.replaceLine(
      imported.coordinates,
      `Se importó el recorrido del archivo. ${IMPORTED_ROUTE_NOTICE}`,
    );
    this.importWarnings.set(imported.warnings);
  }

  protected async importTrip(): Promise<void> {
    const result = await dialogResult(
      openPanelDialog<ImportedTrip, ImportTripData, ImportTripDialog>(
        this.dialog,
        ImportTripDialog,
        { lineId: this.lineId(), lineCode: this.lineCode(), direction: this.direction() },
        { width: '44rem' },
      ),
    );
    if (result) {
      this.importWarnings.set([]);
      this.replaceLine(result.coordinates, `${result.description} ${IMPORTED_ROUTE_NOTICE}`);
    }
  }

  protected rename(index: number, event: Event): void {
    const name = (event.target as HTMLInputElement).value;
    this.setLandmarks(renameLandmark(this.landmarks(), index, name));
  }

  protected move(index: number, offset: -1 | 1): void {
    this.stopPlacing();
    this.setLandmarks(moveLandmark(this.landmarks(), index, offset));
  }

  protected remove(index: number): void {
    this.stopPlacing();
    this.setLandmarks(removeLandmark(this.landmarks(), index));
  }

  protected startPlacing(index: number | null): void {
    if (this.readOnly()) {
      return;
    }
    this.stopPlacing();
    this.placing.set({ index });
    this.stopMapClick = this.adapter().onMapClick((position) => this.place(position));
  }

  protected stopPlacing(): void {
    this.stopMapClick?.();
    this.stopMapClick = null;
    if (this.placing() !== null) {
      this.placing.set(null);
    }
  }

  private place(position: LngLat): void {
    const target = this.placing();
    this.stopPlacing();
    const point = toLngLat(position);
    if (!target || !point) {
      return;
    }
    if (target.index === null) {
      const added = addLandmark(this.landmarks(), { name: '', point }, this.line());
      this.setLandmarks(added.landmarks);
      this.focusName(added.index);
    } else {
      this.setLandmarks(relocateLandmark(this.landmarks(), target.index, point));
      this.focusName(target.index);
    }
  }

  private focusName(index: number): void {
    afterNextRender(() => document.getElementById(`punto-nombre-${index}`)?.focus(), {
      injector: this.injector,
    });
  }

  protected discardChanges(): void {
    if (!window.confirm(DISCARD_ROUTE_MESSAGE)) {
      return;
    }
    this.stopPlacing();
    this.model.set(this.conflict.baseline());
    this.clearFeedback();
    this.lineNotice.set(null);
    this.importWarnings.set([]);
    this.saveAttempted.set(false);
    this.syncDrawing(true);
  }

  protected async reloadAfterConflict(): Promise<void> {
    this.serverErrors.set(null);
    this.notice.set(null);
    await this.conflict.reload();
    this.syncDrawing(false);
  }

  protected reloadGone(): void {
    this.discarded.set(true);
    this.reloadRequested.emit();
  }

  protected async save(): Promise<void> {
    if (this.readOnly() || this.busy()) {
      return;
    }
    this.notice.set(null);
    this.saveAttempted.set(true);
    if (hasBlockingIssues(this.check())) {
      return;
    }
    this.stopPlacing();
    this.clearFeedback();
    this.saving.set(true);
    const sent = this.model();
    const record = this.record();
    try {
      const saved = await firstValueFrom(
        record
          ? this.routesService.updateRoute({
              id: record.id,
              body: toUpdateRequest(sent, record.rowVersion),
            })
          : this.routesService.createRoute({
              body: toCreateRequest(sent, this.lineId(), this.direction()),
            }),
      );
      const current = this.model();
      this.conflict.reset(saved);
      this.saveAttempted.set(false);
      if (!record) {
        this.created.emit(saved);
        return;
      }
      if (!sameRouteModel(sent, current)) {
        this.model.set(mergeEdits(sent, current, routeEditModel(saved)));
      }
      this.syncDrawing(false);
      this.notice.set(SAVED_ROUTE_NOTICE);
    } catch (error) {
      this.handleSaveError(error, sent, record);
    } finally {
      this.saving.set(false);
    }
  }

  private handleSaveError(
    error: unknown,
    sent: RouteEditModel,
    record: RouteResponse | null,
  ): void {
    if (this.conflict.capture(error)) {
      return;
    }
    if (record && isGone(error)) {
      this.gone.set(problemMessage(error));
      return;
    }
    if (!record && isProblem(error, 409, 'conflict')) {
      this.draftExists.set(problemMessage(error));
      return;
    }
    const problem = readProblem(error);
    if (!problem || Object.keys(problem.errors).length === 0) {
      this.formErrors.set([problemMessage(error)]);
      return;
    }
    const mapped = routeServerErrors(problem.errors, parseLine(sent.geometry) ?? []);
    this.serverErrors.set(mapped);
    const marked =
      mapped.geometry.length > 0 ||
      mapped.vertices.length > 0 ||
      mapped.landmarks.length > 0 ||
      Object.keys(mapped.rows).length > 0;
    this.formErrors.set([...mapped.general, ...(marked ? [MARKED_ERRORS_MESSAGE] : [])]);
  }

  protected async publish(): Promise<void> {
    const record = this.record();
    if (!record || this.pending()) {
      return;
    }
    this.notice.set(null);
    this.working.set(true);
    try {
      const result = await dialogResult(
        openPanelDialog<PublishRouteResponse, PublishRouteData, PublishRouteDialog>(
          this.dialog,
          PublishRouteDialog,
          {
            route: record,
            previousVersion: this.previousVersion(),
            reload: () => this.reloadLatest(),
            onGone: (message) => this.gone.set(message),
          },
          { width: '36rem' },
        ),
      );
      if (result) {
        this.discarded.set(true);
        this.published.emit(result);
      }
    } finally {
      this.working.set(false);
    }
  }

  private async reloadLatest(): Promise<RouteResponse> {
    const current = this.record()!;
    const latest = await firstValueFrom(this.routesService.getRoute({ id: current.id }));
    this.clearFeedback();
    this.conflict.reset(latest);
    this.syncDrawing(false);
    return latest;
  }

  protected async deleteDraft(): Promise<void> {
    const record = this.record();
    if (!record) {
      return;
    }
    this.notice.set(null);
    let goneMessage: string | null = null;
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Eliminar el borrador (versión ${record.version})?`,
      message: `Se borran su recorrido y sus puntos de referencia. La ${this.directionName()} publicada no cambia. No se puede deshacer.`,
      confirmLabel: 'Eliminar borrador',
      busyLabel: 'Eliminando…',
      tone: 'danger',
      reload: () => void this.reloadAfterConflict(),
      action: async () => {
        try {
          await firstValueFrom(
            this.routesService.deleteRoute({ id: record.id, rowVersion: record.rowVersion }),
          );
        } catch (error) {
          goneMessage = isGone(error) ? problemMessage(error) : null;
          throw error;
        }
      },
    });
    if (confirmed) {
      this.discarded.set(true);
      this.deleted.emit();
    } else if (goneMessage) {
      this.gone.set(goneMessage);
    }
  }

  private replaceLine(coordinates: LngLat[], message: string): void {
    this.stopPlacing();
    this.setGeometry(coordinates);
    this.syncDrawing(true);
    this.fit(coordinates);
    this.lineNotice.set(message);
  }

  private setGeometry(positions: LngLat[] | null): void {
    const geometry = serializeLine(positions);
    this.serverErrors.update((errors) =>
      errors ? { ...errors, geometry: [], vertices: [] } : errors,
    );
    this.loadFailed.set(false);
    this.model.update((current) => ({ ...current, geometry }));
  }

  private setLandmarks(landmarks: RouteLandmarkDraft[]): void {
    this.serverErrors.update((errors) =>
      errors ? { ...errors, rows: {}, landmarks: [] } : errors,
    );
    this.model.update((current) => ({ ...current, landmarks: serializeLandmarks(landmarks) }));
  }

  private clearFeedback(): void {
    this.conflict.clear();
    this.gone.set(null);
    this.draftExists.set(null);
    this.formErrors.set([]);
    this.serverErrors.set(null);
  }

  private fit(coordinates: readonly LngLat[]): void {
    this.routeMap().fit([coordinates]);
  }

  private onDrawn(geometries: DrawGeometry[]): void {
    const drawn = geometries.find((geometry) => geometry.type === 'LineString');
    const geometry = serializeLine(drawn?.coordinates ?? null);
    const hadLine = this.drawnGeometry !== '';
    this.drawnGeometry = geometry;
    this.setGeometry(drawn ? drawn.coordinates : null);
    if ((geometry !== '') !== hadLine) {
      this.applyDrawMode(untracked(this.frozen));
    }
  }

  private syncDrawing(force: boolean): void {
    const controller = this.controller;
    const geometry = this.model().geometry;
    if (!controller || (!force && geometry === this.drawnGeometry)) {
      return;
    }
    const positions = parseLine(geometry);
    this.drawnGeometry = geometry;
    const loaded = controller.load(
      positions ? [{ type: 'LineString', coordinates: positions }] : [],
    );
    this.loadFailed.set(!loaded);
    this.applyDrawMode(untracked(this.frozen));
  }

  private applyDrawMode(frozen: boolean): void {
    if (frozen) {
      this.controller?.setMode('static');
    } else {
      this.controller?.setMode(this.drawnGeometry !== '' ? 'select' : 'line');
    }
  }
}
