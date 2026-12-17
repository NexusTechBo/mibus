import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  OnInit,
  output,
  signal,
  untracked,
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import {
  form,
  maxLength,
  required,
  submit,
  validate,
  ValidationError,
} from '@angular/forms/signals';
import { firstValueFrom, Subscription } from 'rxjs';
import { ZoneResponse } from '../../../api/models/zone-response';
import { ZonesService } from '../../../api/services/zones.service';
import { EditConflict, mergeEdits } from '../../../shared/forms/concurrency';
import { PendingChanges } from '../../../shared/forms/pending-changes.guard';
import {
  problemMessage,
  problemToFormErrors,
  readProblem,
} from '../../../shared/forms/problem-details';
import {
  GEO_FILE_ACCEPT,
  GeoCandidate,
  GeoFileError,
  readGeoFile,
} from '../../../shared/geo/geo-files';
import { formatArea, ringAreaM2, vertexCount } from '../../../shared/geo/geo-measure';
import { DrawController, DrawGeometry } from '../../../shared/map/drawing';
import { boundsOf, LngLat } from '../../../shared/map/geojson';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { ConflictNotice } from '../../../shared/ui/conflict-notice';
import { FormErrors } from '../../../shared/ui/form-errors';
import { TextField } from '../../../shared/ui/text-field';
import {
  boundaryMessages,
  MAX_ZONE_VERTICES,
  overlappingZoneByName,
  overlappingZoneId,
  parseRing,
  serializeRing,
  vertexErrors,
  ZONE_NAME_MAX_LENGTH,
  ZoneEditModel,
  zoneEditModel,
} from './zone-edit-model';
import { zonePolygon } from './zone-map';

type DrawState = 'loading' | 'ready' | 'failed';

export const ZONE_EFFECT_NOTICE =
  'El límite se aplica de inmediato a la sugerencia de tramo de la app del pasajero (puede tardar hasta 1 min en verse), porque las zonas no tienen versiones.';

export const READ_ONLY_EDITOR_NOTICE =
  'Para editar las zonas use una computadora. Sus cambios se conservan: agrande la ventana para seguir editando y guardar.';

export const DRAW_UNAVAILABLE_NOTICE =
  'El dibujo en el mapa no está disponible. El límite importado queda listo para guardar, pero no se puede ajustar en el mapa hasta que se cargue el dibujo.';

export const LOAD_FAILED_MESSAGE =
  'No se pudo mostrar el límite en el mapa para editarlo (por ejemplo, porque se cruza consigo mismo). Puede guardarlo igual y el servidor lo revisará, o dibujar uno nuevo.';

export const REVIEW_BOUNDARY_NOTICE =
  'Otra persona también cambió el límite. Se conservó el suyo y el límite que guardó la otra persona se ve punteado en el mapa: revise cuál corresponde antes de guardar.';

const DRAW_INSTRUCTIONS =
  'Haga clic en el mapa para marcar cada vértice y vuelva a hacer clic en el primero para cerrar el límite.';
const EDIT_INSTRUCTIONS =
  'Arrastre los vértices para ajustar el límite. Arrastre el punto medio de un lado para agregar un vértice y haga clic derecho sobre un vértice para quitarlo. Cerca de otra zona, los vértices se pegan a su borde para que compartan el límite sin superponerse.';
const FIT_PADDING = 48;

@Component({
  selector: 'app-zone-editor',
  imports: [TextField, FormErrors, ConflictNotice],
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
  template: `
    <form class="flex flex-col gap-4 p-4" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold">{{ zone() ? 'Editar zona' : 'Nueva zona' }}</h2>
      <div aria-live="polite">
        @if (readOnly()) {
          <p class="alert-warning" role="status">{{ readOnlyNotice }}</p>
        }
      </div>

      <fieldset class="flex min-w-0 flex-col gap-4" [disabled]="readOnly()">
        <app-text-field
          [field]="zoneForm.name"
          label="Nombre"
          autocomplete="off"
          hint="Ej.: Cercado, Quillacollo"
        />

        <section class="flex flex-col gap-2" aria-labelledby="zona-limite-titulo">
          <h3 id="zona-limite-titulo" class="field-label">Límite</h3>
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
            <p class="text-sm font-medium" data-testid="zone-measure">{{ text }}</p>
          }
          <div class="flex flex-wrap gap-2">
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="drawState() !== 'ready' || !boundary()"
              (click)="redraw()"
            >
              Dibujar de nuevo
            </button>
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="importing()"
              (click)="fileInput.click()"
            >
              {{ importing() ? 'Leyendo el archivo…' : 'Importar KML o GeoJSON' }}
            </button>
            <input
              #fileInput
              type="file"
              class="sr-only"
              tabindex="-1"
              aria-label="Archivo KML o GeoJSON"
              [accept]="fileAccept"
              (change)="onFile($event)"
            />
          </div>

          @if (candidates().length > 1) {
            <fieldset class="flex flex-col gap-2 rounded-control border border-border p-3">
              <legend class="px-1 text-sm font-semibold">
                El archivo tiene {{ candidates().length }} polígonos: elija uno
              </legend>
              <ul class="flex max-h-72 flex-col gap-1 overflow-y-auto">
                @for (candidate of candidates(); track $index) {
                  <li class="flex items-center justify-between gap-2 text-sm">
                    <span class="min-w-0 truncate">{{ candidate.name }}</span>
                    <button
                      type="button"
                      class="btn btn-secondary btn-sm shrink-0"
                      [attr.aria-label]="'Usar «' + candidate.name + '»'"
                      (click)="useCandidate(candidate)"
                    >
                      Usar
                    </button>
                  </li>
                }
              </ul>
              <button type="button" class="btn-link self-start" (click)="candidates.set([])">
                Cancelar la importación
              </button>
            </fieldset>
          }

          <div aria-live="polite" class="flex flex-col gap-2">
            @if (importWarnings().length > 0) {
              <div class="alert-warning" role="status">
                @for (warning of importWarnings(); track $index) {
                  <p>{{ warning }}</p>
                }
              </div>
            }
            @if (boundaryProblems().length > 0) {
              <div class="alert-danger" role="alert" data-testid="boundary-errors">
                @for (message of boundaryProblems(); track $index) {
                  <p>{{ message }}</p>
                }
              </div>
            }
          </div>
        </section>
      </fieldset>

      <div aria-live="polite">
        @if (reviewing()) {
          <p class="alert-warning" role="status">{{ reviewNotice }}</p>
        }
      </div>
      <app-conflict-notice
        [message]="conflict.message()"
        [notice]="conflict.notice()"
        [reloading]="conflict.reloading()"
        (reload)="reloadAfterConflict()"
      />
      <app-form-errors [form]="zoneForm" />
      <p class="text-[13px] text-muted">{{ effectNotice }}</p>
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="zoneForm().submitting()"
          (click)="cancelled.emit()"
        >
          Cancelar
        </button>
        <button
          type="submit"
          class="btn btn-primary"
          [disabled]="readOnly() || zoneForm().submitting()"
        >
          {{ zoneForm().submitting() ? 'Guardando…' : 'Guardar zona' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ZoneEditor implements OnInit, PendingChanges {
  private readonly zonesService = inject(ZonesService);
  private controller: DrawController | null = null;
  private changesSubscription: Subscription | null = null;
  private drawnGeometry = '';
  private destroyed = false;

  readonly zone = input<ZoneResponse | null>(null);
  readonly adapter = input.required<MapAdapter>();
  readonly others = input<readonly ZoneResponse[]>([]);
  readonly readOnly = input(false);
  readonly saved = output<ZoneResponse>();
  readonly cancelled = output<void>();
  readonly highlightZone = output<string | null>();
  readonly reviewRing = output<LngLat[] | null>();

  protected readonly fileAccept = GEO_FILE_ACCEPT.polygon;
  protected readonly effectNotice = ZONE_EFFECT_NOTICE;
  protected readonly reviewNotice = REVIEW_BOUNDARY_NOTICE;
  protected readonly readOnlyNotice = READ_ONLY_EDITOR_NOTICE;
  protected readonly drawUnavailableNotice = DRAW_UNAVAILABLE_NOTICE;
  protected readonly loadFailedMessage = LOAD_FAILED_MESSAGE;
  protected readonly loadFailed = signal(false);
  protected readonly drawState = signal<DrawState>('loading');
  protected readonly importing = signal(false);
  protected readonly candidates = signal<GeoCandidate[]>([]);
  protected readonly importWarnings = signal<string[]>([]);
  protected readonly serverBoundaryErrors = signal<string[]>([]);
  protected readonly reviewing = signal(false);

  protected readonly model = signal<ZoneEditModel>(zoneEditModel(null));
  protected readonly conflict = new EditConflict<ZoneResponse, ZoneEditModel>(
    null,
    this.model,
    zoneEditModel,
    (id) => firstValueFrom(this.zonesService.getZone({ id })),
    (original, edited, latest) => this.mergeZone(original, edited, latest),
  );

  protected readonly zoneForm = form(this.model, (path) => {
    required(path.name, { message: 'Ingrese el nombre de la zona.' });
    maxLength(path.name, ZONE_NAME_MAX_LENGTH, {
      message: `El nombre de la zona no puede tener más de ${ZONE_NAME_MAX_LENGTH} caracteres.`,
    });
    required(path.geometry, { message: 'Dibuje el límite de la zona en el mapa o impórtelo.' });
    validate(path.geometry, ({ value }) => {
      const count = vertexCount(parseRing(value()) ?? []);
      return count > MAX_ZONE_VERTICES
        ? {
            kind: 'maxVertices',
            message: `El límite tiene ${count} puntos; puede tener como máximo ${MAX_ZONE_VERTICES}.`,
          }
        : undefined;
    });
  });

  protected readonly boundary = computed(() => parseRing(this.model().geometry));
  protected readonly measure = computed(() => {
    const positions = this.boundary();
    if (!positions) {
      return null;
    }
    const count = vertexCount(positions);
    return `Área aproximada: ${formatArea(ringAreaM2(positions))} · ${count} ${count === 1 ? 'vértice' : 'vértices'}`;
  });
  protected readonly drawUnavailable = computed(
    () => this.drawState() === 'failed' && this.boundary() !== null,
  );
  protected readonly instructions = computed(() =>
    this.boundary() ? EDIT_INSTRUCTIONS : DRAW_INSTRUCTIONS,
  );
  protected readonly boundaryProblems = computed(() => {
    const field = this.zoneForm.geometry();
    const local = field.touched()
      ? field
          .errors()
          .map((error) => error.message)
          .filter((message): message is string => !!message)
      : [];
    return [...local, ...this.serverBoundaryErrors()];
  });
  private readonly pending = computed(() => {
    const current = this.model();
    const baseline = this.conflict.baseline();
    return current.name !== baseline.name || current.geometry !== baseline.geometry;
  });

  constructor() {
    effect(() => {
      const readOnly = this.readOnly();
      if (this.drawState() === 'ready') {
        untracked(() => this.applyDrawMode(readOnly));
      }
    });
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.changesSubscription?.unsubscribe();
      this.controller?.destroy();
      this.controller = null;
    });
  }

  ngOnInit(): void {
    const zone = this.zone();
    if (zone) {
      this.conflict.reset(zone);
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
      const controller = await this.adapter().startDrawing({
        snapTargets: this.others().map(zonePolygon),
      });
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
    this.clearBoundaryFeedback();
    this.importWarnings.set([]);
    this.model.update((current) => ({ ...current, geometry: '' }));
    this.syncDrawing(true);
  }

  protected async onFile(event: Event): Promise<void> {
    const fileInput = event.target as HTMLInputElement;
    const file = fileInput.files?.[0];
    fileInput.value = '';
    if (!file) {
      return;
    }
    this.importing.set(true);
    this.candidates.set([]);
    this.importWarnings.set([]);
    this.clearBoundaryFeedback();
    try {
      const result = await readGeoFile(file, { kinds: ['polygon'] });
      this.importWarnings.set(result.warnings);
      if (result.candidates.length === 1) {
        this.useCandidate(result.candidates[0]);
      } else {
        this.candidates.set(result.candidates);
      }
    } catch (error) {
      this.serverBoundaryErrors.set([
        error instanceof GeoFileError
          ? error.message
          : 'No se pudo leer el archivo. Revise que sea un KML o GeoJSON e intente de nuevo.',
      ]);
    } finally {
      this.importing.set(false);
    }
  }

  protected useCandidate(candidate: GeoCandidate): void {
    this.candidates.set([]);
    this.clearBoundaryFeedback();
    const count = vertexCount(candidate.coordinates);
    if (count > MAX_ZONE_VERTICES) {
      this.serverBoundaryErrors.set([
        `«${candidate.name}» tiene ${count} puntos; el límite puede tener como máximo ${MAX_ZONE_VERTICES}. Simplifíquelo antes de importarlo.`,
      ]);
      return;
    }
    this.model.update((current) => ({
      ...current,
      geometry: serializeRing(candidate.coordinates),
    }));
    this.syncDrawing(true);
    const bounds = boundsOf([candidate.coordinates]);
    if (bounds) {
      this.adapter().fitBounds(bounds, FIT_PADDING);
    }
  }

  protected async reloadAfterConflict(): Promise<void> {
    await this.conflict.reload();
    this.syncDrawing(false);
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    if (this.readOnly()) {
      return;
    }
    void submit(this.zoneForm, async () => {
      this.conflict.clear();
      this.clearBoundaryFeedback();
      const value = this.model();
      const positions = parseRing(value.geometry) ?? [];
      const body = {
        name: value.name.trim(),
        geometry: { type: 'Polygon' as const, coordinates: [positions] },
      };
      try {
        const current = this.conflict.record();
        const saved = await firstValueFrom(
          current
            ? this.zonesService.updateZone({
                id: current.id,
                body: { ...body, version: current.version },
              })
            : this.zonesService.createZone({ body }),
        );
        this.conflict.reset(saved);
        this.reviewing.set(false);
        this.reviewRing.emit(null);
        this.saved.emit(saved);
        return undefined;
      } catch (error) {
        return this.handleSaveError(error, positions);
      }
    });
  }

  private handleSaveError(
    error: unknown,
    sentRing: LngLat[],
  ): ValidationError.WithOptionalFieldTree[] | undefined {
    if (this.conflict.capture(error)) {
      return undefined;
    }
    const problem = readProblem(error);
    if (problem?.status === 422 && problem.type === 'business-rule') {
      this.serverBoundaryErrors.set([problemMessage(error)]);
      const zoneId = error instanceof HttpErrorResponse ? overlappingZoneId(error.error) : null;
      this.highlightZone.emit(
        zoneId ?? overlappingZoneByName(problem.detail, this.others())?.id ?? null,
      );
      return undefined;
    }
    const errors = problem?.errors ?? {};
    const vertices = vertexErrors(errors, sentRing);
    const boundary = [...boundaryMessages(errors), ...vertices.map((item) => item.message)];
    if (boundary.length > 0) {
      this.serverBoundaryErrors.set(boundary);
      this.controller?.highlight(vertices.find((item) => item.position)?.position ?? null);
    }
    const handled = new Set(boundary);
    return problemToFormErrors(error, this.zoneForm).filter((item) =>
      item.fieldTree === undefined
        ? !handled.has(item.message ?? '')
        : item.fieldTree !== this.zoneForm.geometry,
    );
  }

  private mergeZone(
    original: ZoneEditModel,
    edited: ZoneEditModel,
    latest: ZoneEditModel,
  ): ZoneEditModel {
    const bothChanged =
      edited.geometry !== original.geometry &&
      latest.geometry !== original.geometry &&
      edited.geometry !== latest.geometry;
    this.reviewing.set(bothChanged);
    this.reviewRing.emit(bothChanged ? parseRing(latest.geometry) : null);
    return mergeEdits(original, edited, latest);
  }

  private onDrawn(geometries: DrawGeometry[]): void {
    const polygon = geometries.find((geometry) => geometry.type === 'Polygon');
    const geometry = serializeRing(polygon?.coordinates[0]);
    const hadRing = this.drawnGeometry !== '';
    this.drawnGeometry = geometry;
    this.loadFailed.set(false);
    this.clearBoundaryFeedback();
    this.model.update((current) => ({ ...current, geometry }));
    if (geometry !== '' && !hadRing) {
      this.controller?.setMode('select');
    } else if (geometry === '' && hadRing) {
      this.controller?.setMode('polygon');
    }
  }

  private syncDrawing(force: boolean): void {
    const controller = this.controller;
    const geometry = this.model().geometry;
    if (!controller || (!force && geometry === this.drawnGeometry)) {
      return;
    }
    const positions = parseRing(geometry);
    this.drawnGeometry = geometry;
    const loaded = controller.load(
      positions ? [{ type: 'Polygon', coordinates: [positions] }] : [],
    );
    this.loadFailed.set(!loaded);
    this.applyDrawMode(this.readOnly());
  }

  private applyDrawMode(readOnly: boolean): void {
    if (readOnly) {
      this.controller?.setMode('static');
    } else {
      this.controller?.setMode(this.drawnGeometry !== '' ? 'select' : 'polygon');
    }
  }

  private clearBoundaryFeedback(): void {
    this.serverBoundaryErrors.set([]);
    this.controller?.highlight(null);
    this.highlightZone.emit(null);
  }
}
