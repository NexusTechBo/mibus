import { Dialog } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  OnInit,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, FormField, submit, validate, ValidationError } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { FareTableResponse } from '../../api/models/fare-table-response';
import { PassengerCategory } from '../../api/models/passenger-category';
import { PublishFareTableResponse } from '../../api/models/publish-fare-table-response';
import { FaresService } from '../../api/services/fares.service';
import { ZonesService } from '../../api/services/zones.service';
import { EditConflict } from '../../shared/forms/concurrency';
import { PendingChanges } from '../../shared/forms/pending-changes.guard';
import {
  isProblem,
  problemMessage,
  readProblem,
  SERVER_ERROR_KIND,
} from '../../shared/forms/problem-details';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../shared/paging/all-pages';
import { confirmAction } from '../../shared/ui/confirm-dialog';
import { ConflictNotice } from '../../shared/ui/conflict-notice';
import { dialogResult, openPanelDialog } from '../../shared/ui/dialog';
import { FormErrors } from '../../shared/ui/form-errors';
import { Icon } from '../../shared/ui/icon';
import { MoneyField } from '../../shared/ui/money-field';
import { NumberField } from '../../shared/ui/number-field';
import { SelectField } from '../../shared/ui/select-field';
import { TextField } from '../../shared/ui/text-field';
import {
  addZone,
  cellKey,
  DISCOUNTABLE_CATEGORIES,
  DiscountableCategory,
  DraftModel,
  draftErrors,
  effectiveError,
  emptyDraft,
  FARE_CATEGORIES,
  fareText,
  isDiscount,
  localCellErrors,
  MAX_DISCOUNT_PERCENT,
  MAX_SCHEDULE_DAYS,
  mergeDraft,
  MIN_DISCOUNT_PERCENT,
  missingSegmentCount,
  passengerRows,
  removeSegment,
  removeZone,
  restoreSegments,
  sameDraft,
  segmentLabelIn,
  setAmount,
  toDraftModel,
  toUpdateRequest,
} from './fare-draft-model';
import { CALCULATION_OPTIONS, CATEGORY_LABELS, CATEGORY_REQUIREMENTS } from './fare-labels';
import { FarePassengerPreview } from './fare-passenger-preview';
import { PublishFareData, PublishFareDialog } from './publish-fare-dialog';

interface ServerCellErrors {
  cells: Record<string, string>;
  segments: Record<string, string>;
}

const NO_SERVER_ERRORS: ServerCellErrors = { cells: {}, segments: {} };

export const ARCHIVED_ZONE_MESSAGE = 'Zona archivada: quite este tramo';
export const SAVED_NOTICE = 'Borrador guardado.';
const CELL_ERRORS_MESSAGE = 'Hay montos con errores. Corríjalos antes de guardar.';
const MARKED_ERRORS_MESSAGE = 'Revise los montos y tramos marcados.';

@Component({
  selector: 'app-fare-draft-editor',
  imports: [
    RouterLink,
    FormField,
    Icon,
    MoneyField,
    NumberField,
    SelectField,
    TextField,
    FormErrors,
    ConflictNotice,
    FarePassengerPreview,
  ],
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
  template: `
    <div class="flex flex-col gap-4">
      <div class="flex flex-wrap items-center gap-2">
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="save()">
          {{ draftForm().submitting() ? 'Guardando…' : 'Guardar borrador' }}
        </button>
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="busy() || pending()"
          [attr.aria-describedby]="pending() ? 'publicar-ayuda' : null"
          (click)="publish()"
        >
          Publicar
        </button>
        <button
          type="button"
          class="btn btn-secondary text-danger"
          [disabled]="busy()"
          (click)="remove()"
        >
          Eliminar borrador
        </button>
        @if (pending()) {
          <p id="publicar-ayuda" class="text-sm text-muted">Guarde los cambios antes de publicar</p>
        }
      </div>

      <div class="flex flex-col gap-2" aria-live="polite">
        @if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
        @if (blocked()) {
          <p class="alert-danger" role="alert">{{ cellErrorsMessage }}</p>
        }
        @if (gone(); as message) {
          <div class="alert-warning flex flex-col items-start gap-2" role="alert">
            <p>{{ message }}</p>
            <button type="button" class="btn btn-secondary btn-sm" (click)="reloadGone()">
              Volver a cargar
            </button>
          </div>
        }
        <app-conflict-notice
          [message]="conflict.message()"
          [notice]="conflict.notice()"
          [reloading]="conflict.reloading()"
          (reload)="reload()"
        />
        <app-form-errors [form]="draftForm" />
      </div>

      @if (warnings().length > 0) {
        <div class="alert-warning flex flex-col gap-1" role="status">
          <p class="font-semibold">Advertencias</p>
          <ul class="list-disc pl-5">
            @for (warning of warnings(); track warning.code + warning.message) {
              <li>{{ warning.message }}</li>
            }
          </ul>
        </div>
      }

      <div class="flex flex-wrap items-start gap-4">
        <div class="flex min-w-0 grow-[2] basis-[520px] flex-col gap-4">
          <section class="card flex flex-col gap-3 p-5" aria-labelledby="vigencia-titulo">
            <h2 id="vigencia-titulo" class="text-base font-bold">Vigencia</h2>
            <fieldset class="flex flex-col gap-2">
              <legend class="sr-only">Desde cuándo rige la tarifa</legend>
              <label class="flex min-h-11 items-center gap-2 text-sm">
                <input type="radio" value="onPublish" [formField]="draftForm.effectiveMode" />
                Al publicar
              </label>
              <label class="flex min-h-11 items-center gap-2 text-sm">
                <input type="radio" value="scheduled" [formField]="draftForm.effectiveMode" />
                En una fecha y hora (hora de La Paz)
              </label>
            </fieldset>
            @if (model().effectiveMode === 'scheduled') {
              <div class="grid gap-3 sm:grid-cols-2">
                <app-text-field type="date" [field]="draftForm.effectiveDate" label="Fecha" />
                <app-text-field
                  type="time"
                  [field]="draftForm.effectiveTime"
                  label="Hora"
                  hint="Hora de La Paz; 00:00 por defecto."
                />
              </div>
              <p class="text-[13px] text-muted">
                Se puede programar hasta {{ maxScheduleDays }} días por adelantado.
              </p>
            }
          </section>

          <section class="card flex flex-col gap-3 p-5" aria-labelledby="zonas-titulo">
            <h2 id="zonas-titulo" class="text-base font-bold">Zonas de la tarifa</h2>
            @if (zonesResource.status() === 'error') {
              <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
                <span class="grow">No se pudieron cargar las zonas de la central.</span>
                <button
                  type="button"
                  class="btn btn-secondary btn-sm"
                  (click)="zonesResource.reload()"
                >
                  Reintentar
                </button>
              </div>
            } @else if (zonesLoaded() && activeZones().length === 0) {
              <p class="alert-warning">
                Primero cree las zonas tarifarias en
                <a routerLink="/rutas/zonas" class="font-semibold underline">Rutas y zonas</a>.
              </p>
            }
            @if (model().zones.length > 0) {
              <ul class="flex flex-wrap gap-2" aria-label="Zonas de la tarifa">
                @for (zone of model().zones; track zone.id) {
                  <li
                    class="flex min-h-9 items-center gap-1 rounded-full px-3 text-sm font-semibold"
                    [class]="
                      archivedZoneIds().has(zone.id)
                        ? 'bg-danger-bg text-danger'
                        : 'bg-primary-soft text-primary-dark'
                    "
                  >
                    {{ zone.name }}
                    @if (archivedZoneIds().has(zone.id)) {
                      <span class="font-normal">(archivada)</span>
                    }
                    <button
                      type="button"
                      class="flex size-8 items-center justify-center rounded-full hover:bg-surface"
                      [attr.aria-label]="'Quitar zona ' + zone.name"
                      (click)="dropZone(zone.id)"
                    >
                      <app-icon name="close" [size]="16" />
                    </button>
                  </li>
                }
              </ul>
            }
            @if (availableZones().length > 0) {
              <label class="flex max-w-md flex-col gap-1.5">
                <span class="field-label">Agregar zona</span>
                <select class="field-input" (change)="onAddZone($event)">
                  <option value="" selected>Elija una zona…</option>
                  @for (zone of availableZones(); track zone.id) {
                    <option [value]="zone.id">{{ zone.name }}</option>
                  }
                </select>
              </label>
            }
            <p class="text-[13px] text-muted">
              Al agregar una zona se crean sus tramos: dentro de la zona y con cada zona de la
              tarifa. Un tramo cuesta lo mismo en los dos sentidos.
            </p>
          </section>

          <section class="card flex flex-col" aria-labelledby="tramos-titulo">
            <div class="flex flex-wrap items-center justify-between gap-3 p-5">
              <div>
                <h2 id="tramos-titulo" class="text-base font-bold">Tramos</h2>
                <p class="text-[13px] text-muted">
                  Montos en bolivianos. Una celda vacía queda por definir (el pasajero ve «Bs —»).
                </p>
              </div>
              @if (missing() > 0) {
                <button type="button" class="btn btn-secondary btn-sm" (click)="restore()">
                  Restaurar tramos ({{ missing() }})
                </button>
              }
            </div>
            @if (rows().length === 0) {
              <p class="p-5 text-sm text-muted">Agregue zonas para crear los tramos.</p>
            } @else {
              <div class="overflow-x-auto">
                <table class="data-table min-w-[760px]">
                  <caption class="sr-only">
                    Montos por tramo y categoría
                  </caption>
                  <thead>
                    <tr>
                      <th scope="col" class="pl-5">Tramo</th>
                      @for (category of categories; track category) {
                        <th scope="col">{{ categoryLabels[category] }}</th>
                      }
                      <th scope="col"><span class="sr-only">Acciones</span></th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (row of rows(); track row.key) {
                      <tr [attr.data-tramo]="row.key">
                        <th scope="row" class="pl-5 font-semibold">
                          <span class="block">{{ row.label }}</span>
                          @if (row.archived) {
                            <span class="block text-xs font-normal text-danger">{{
                              archivedMessage
                            }}</span>
                          }
                          @if (row.error; as message) {
                            <span class="block text-xs font-normal text-danger">{{ message }}</span>
                          }
                        </th>
                        @for (category of categories; track category) {
                          <td>
                            @if (row.discounted[category]) {
                              <span class="block text-sm text-muted">
                                {{ fareText(row.preview[category]) }}
                                <span class="text-xs">(con descuento)</span>
                              </span>
                            } @else {
                              <app-money-field
                                [value]="row.amounts[category]"
                                (valueChange)="setCell(row.key, category, $event)"
                                [label]="categoryLabels[category] + ', ' + row.label"
                                [error]="row.errors[category]"
                                [revealErrors]="saveAttempted()"
                                placeholder="Por definir"
                              />
                            }
                          </td>
                        }
                        <td>
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [attr.aria-label]="'Quitar tramo ' + row.label"
                            (click)="dropSegment(row.key)"
                          >
                            Quitar tramo
                          </button>
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          </section>

          <section class="card flex flex-col gap-4 p-5" aria-labelledby="categorias-titulo">
            <h2 id="categorias-titulo" class="text-base font-bold">Categorías de pasajero</h2>
            <div class="flex flex-col gap-1">
              <p class="font-semibold">General</p>
              <p class="text-sm text-muted">
                Monto fijo por tramo. Es obligatoria en cada tramo para publicar.
              </p>
            </div>
            @for (category of discountable; track category) {
              <div class="flex flex-col gap-3 border-t border-divider pt-3">
                <p class="font-semibold">
                  {{ categoryLabels[category] }}
                  <span class="text-sm font-normal text-muted"
                    >· Requiere {{ requirements[category] }}</span
                  >
                </p>
                <div class="grid gap-3 sm:grid-cols-2">
                  <app-select-field
                    [field]="draftForm.categories[category].calculation"
                    [label]="'Cálculo de ' + categoryLabels[category]"
                    [options]="calculationOptions"
                  />
                  @if (discounted()[category]) {
                    <app-number-field
                      [field]="draftForm.categories[category].discountPercent"
                      [label]="'Descuento de ' + categoryLabels[category] + ' (%)'"
                      hint="Sobre la General, redondeado a 10 centavos."
                    />
                  } @else {
                    <p class="self-center text-sm text-muted">
                      Escriba el monto en cada tramo o déjelo por definir.
                    </p>
                  }
                </div>
              </div>
            }
          </section>
        </div>

        <app-fare-passenger-preview
          class="min-w-0 grow basis-[320px] lg:sticky lg:top-0"
          [model]="model()"
          description="La app del pasajero muestra la tabla vigente de la línea."
        />
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FareDraftEditor implements OnInit, PendingChanges {
  private readonly fares = inject(FaresService);
  private readonly zones = inject(ZonesService);
  private readonly dialog = inject(Dialog);

  readonly table = input.required<FareTableResponse>();
  readonly published = output<PublishFareTableResponse>();
  readonly deleted = output<void>();
  readonly reloadRequested = output<void>();

  protected readonly categories = FARE_CATEGORIES;
  protected readonly discountable = DISCOUNTABLE_CATEGORIES;
  protected readonly categoryLabels = CATEGORY_LABELS;
  protected readonly requirements = CATEGORY_REQUIREMENTS;
  protected readonly calculationOptions = CALCULATION_OPTIONS;
  protected readonly maxScheduleDays = MAX_SCHEDULE_DAYS;
  protected readonly archivedMessage = ARCHIVED_ZONE_MESSAGE;
  protected readonly cellErrorsMessage = CELL_ERRORS_MESSAGE;
  protected readonly fareText = fareText;

  protected readonly model = signal<DraftModel>(emptyDraft());
  protected readonly conflict = new EditConflict<FareTableResponse, DraftModel>(
    null,
    this.model,
    toDraftModel,
    (id) => firstValueFrom(this.fares.getFareTable({ id })),
    mergeDraft,
  );
  protected readonly notice = signal<string | null>(null);
  private readonly serverErrors = signal<ServerCellErrors>(NO_SERVER_ERRORS);
  protected readonly saveAttempted = signal(false);
  protected readonly gone = signal<string | null>(null);
  private readonly working = signal(false);
  private readonly discarded = signal(false);

  protected readonly draftForm = form(this.model, (path) => {
    for (const category of DISCOUNTABLE_CATEGORIES) {
      const setting = path.categories[category];
      validate(setting.discountPercent, ({ value, valueOf }) => {
        if (valueOf(setting.calculation) !== 'DiscountPercent') {
          return undefined;
        }
        const percent = value();
        if (percent === null || percent === undefined || Number.isNaN(percent)) {
          return { kind: 'required', message: 'Ingrese el porcentaje de descuento.' };
        }
        return Number.isInteger(percent) &&
          percent >= MIN_DISCOUNT_PERCENT &&
          percent <= MAX_DISCOUNT_PERCENT
          ? undefined
          : {
              kind: 'range',
              message: `El descuento debe ser un número entero de ${MIN_DISCOUNT_PERCENT} a ${MAX_DISCOUNT_PERCENT} %.`,
            };
      });
    }
    validate(path.effectiveDate, ({ valueOf }) => {
      const message = effectiveError({
        ...emptyDraft(),
        effectiveMode: valueOf(path.effectiveMode),
        effectiveDate: valueOf(path.effectiveDate),
        effectiveTime: valueOf(path.effectiveTime),
      });
      return message ? { kind: 'effective-from', message } : undefined;
    });
  });

  protected readonly zonesResource = rxResource({
    stream: () =>
      fetchAllPages((page) =>
        this.zones.listZones({ status: 'Active', page, pageSize: MAX_PAGE_SIZE }),
      ),
  });

  protected readonly zonesLoaded = computed(() => this.zonesResource.hasValue());
  protected readonly activeZones = computed(() =>
    this.zonesResource.hasValue() ? this.zonesResource.value() : [],
  );
  protected readonly archivedZoneIds = computed(() => {
    if (!this.zonesLoaded()) {
      return new Set<string>();
    }
    const active = new Set(this.activeZones().map((zone) => zone.id));
    return new Set(
      this.model()
        .zones.filter((zone) => !active.has(zone.id))
        .map((zone) => zone.id),
    );
  });
  protected readonly availableZones = computed(() => {
    const used = new Set(this.model().zones.map((zone) => zone.id));
    return this.activeZones()
      .filter((zone) => !used.has(zone.id))
      .sort((a, b) => a.name.localeCompare(b.name, 'es'));
  });

  protected readonly warnings = computed(() => this.conflict.record()?.warnings ?? []);
  protected readonly missing = computed(() => missingSegmentCount(this.model()));
  protected readonly localErrors = computed(() => localCellErrors(this.model()));
  protected readonly blocked = computed(
    () => this.saveAttempted() && Object.keys(this.localErrors()).length > 0,
  );
  protected readonly discounted = computed(() => {
    const model = this.model();
    return {
      Student: isDiscount(model, 'Student'),
      Senior: isDiscount(model, 'Senior'),
    } as Record<DiscountableCategory, boolean>;
  });

  protected readonly rows = computed(() => {
    const model = this.model();
    const local = this.localErrors();
    const server = this.serverErrors();
    const archived = this.archivedZoneIds();
    const preview = new Map(passengerRows(model).map((row) => [row.key, row.amounts]));
    return model.segments.map((segment) => {
      const errorFor = (category: PassengerCategory) => {
        const key = cellKey(segment.key, category);
        const invalidFormat = Number.isNaN(segment.amounts[category]);
        return server.cells[key] ?? (invalidFormat ? null : local[key]) ?? null;
      };
      return {
        key: segment.key,
        label: segmentLabelIn(model, segment),
        amounts: segment.amounts,
        preview: preview.get(segment.key)!,
        archived: archived.has(segment.originZoneId) || archived.has(segment.destinationZoneId),
        error: server.segments[segment.key] ?? null,
        discounted: {
          General: false,
          Student: isDiscount(model, 'Student'),
          Senior: isDiscount(model, 'Senior'),
        } as Record<PassengerCategory, boolean>,
        errors: {
          General: errorFor('General'),
          Student: errorFor('Student'),
          Senior: errorFor('Senior'),
        } as Record<PassengerCategory, string | null>,
      };
    });
  });

  readonly pending = computed(
    () =>
      !this.discarded() &&
      this.conflict.record() !== null &&
      !sameDraft(this.model(), this.conflict.baseline()),
  );
  protected readonly busy = computed(
    () => this.working() || this.draftForm().submitting() || this.conflict.reloading(),
  );

  ngOnInit(): void {
    this.conflict.reset(this.table());
  }

  hasPendingChanges(): boolean {
    return this.pending();
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.pending()) {
      event.preventDefault();
    }
  }

  protected setCell(key: string, category: PassengerCategory, value: number | null): void {
    this.model.update((model) => setAmount(model, key, category, value));
    this.serverErrors.update((errors) => {
      const cell = cellKey(key, category);
      if (!(cell in errors.cells)) {
        return errors;
      }
      const cells = { ...errors.cells };
      delete cells[cell];
      return { ...errors, cells };
    });
    this.notice.set(null);
  }

  protected onAddZone(event: Event): void {
    const select = event.target as HTMLSelectElement;
    const zone = this.activeZones().find((item) => item.id === select.value);
    select.value = '';
    if (zone) {
      this.model.update((model) => addZone(model, { id: zone.id, name: zone.name }));
      this.notice.set(null);
    }
  }

  protected dropZone(zoneId: string): void {
    this.model.update((model) => removeZone(model, zoneId));
    this.notice.set(null);
  }

  protected dropSegment(key: string): void {
    this.model.update((model) => removeSegment(model, key));
    this.notice.set(null);
  }

  protected restore(): void {
    this.model.update(restoreSegments);
    this.notice.set(null);
  }

  protected async reload(): Promise<void> {
    this.serverErrors.set(NO_SERVER_ERRORS);
    this.notice.set(null);
    await this.conflict.reload();
  }

  protected reloadGone(): void {
    this.discarded.set(true);
    this.reloadRequested.emit();
  }

  protected async save(): Promise<void> {
    this.notice.set(null);
    this.saveAttempted.set(true);
    if (Object.keys(this.localErrors()).length > 0) {
      return;
    }
    this.saveAttempted.set(false);
    await submit(this.draftForm, async () => {
      const record = this.conflict.record();
      if (!record) {
        return undefined;
      }
      this.conflict.clear();
      this.gone.set(null);
      this.serverErrors.set(NO_SERVER_ERRORS);
      const sent = this.model();
      try {
        const saved = await firstValueFrom(
          this.fares.updateFareTable({
            id: record.id,
            body: toUpdateRequest(sent, record.rowVersion),
          }),
        );
        const current = this.model();
        const savedModel = toDraftModel(saved);
        this.conflict.reset(saved);
        if (!sameDraft(sent, current)) {
          this.model.set(mergeDraft(sent, current, savedModel));
        }
        this.notice.set(SAVED_NOTICE);
        return undefined;
      } catch (error) {
        if (this.conflict.capture(error)) {
          return undefined;
        }
        if (isProblem(error, 409, 'conflict') || isProblem(error, 404)) {
          this.gone.set(problemMessage(error));
          return undefined;
        }
        return this.toFormErrors(error, sent);
      }
    });
  }

  private toFormErrors(error: unknown, sent: DraftModel): ValidationError.WithOptionalFieldTree[] {
    const problem = readProblem(error);
    if (!problem || Object.keys(problem.errors).length === 0) {
      return [{ kind: SERVER_ERROR_KIND, message: problemMessage(error) }];
    }
    const mapped = draftErrors(problem.errors, sent);
    this.serverErrors.set({ cells: mapped.cells, segments: mapped.segments });
    const result: ValidationError.WithOptionalFieldTree[] = [];
    for (const category of DISCOUNTABLE_CATEGORIES) {
      const message = mapped.categories[category];
      if (message) {
        result.push({
          kind: SERVER_ERROR_KIND,
          message,
          fieldTree: this.draftForm.categories[category].discountPercent,
        });
      }
    }
    if (mapped.effectiveFrom) {
      result.push(
        sent.effectiveMode === 'scheduled'
          ? {
              kind: SERVER_ERROR_KIND,
              message: mapped.effectiveFrom,
              fieldTree: this.draftForm.effectiveDate,
            }
          : { kind: SERVER_ERROR_KIND, message: mapped.effectiveFrom },
      );
    }
    for (const message of mapped.general) {
      result.push({ kind: SERVER_ERROR_KIND, message });
    }
    if (Object.keys(mapped.cells).length > 0 || Object.keys(mapped.segments).length > 0) {
      result.push({ kind: SERVER_ERROR_KIND, message: MARKED_ERRORS_MESSAGE });
    }
    return result;
  }

  protected async publish(): Promise<void> {
    const record = this.conflict.record();
    if (!record || this.pending()) {
      return;
    }
    this.notice.set(null);
    this.working.set(true);
    try {
      const result = await dialogResult(
        openPanelDialog<PublishFareTableResponse, PublishFareData, PublishFareDialog>(
          this.dialog,
          PublishFareDialog,
          { table: record, reload: () => this.reloadLatest() },
          { width: '36rem' },
        ),
      );
      if (result) {
        this.published.emit(result);
      }
    } finally {
      this.working.set(false);
    }
  }

  private async reloadLatest(): Promise<FareTableResponse> {
    const current = this.conflict.record()!;
    const latest = await firstValueFrom(this.fares.getFareTable({ id: current.id }));
    this.serverErrors.set(NO_SERVER_ERRORS);
    this.conflict.reset(latest);
    return latest;
  }

  protected async remove(): Promise<void> {
    const record = this.conflict.record();
    if (!record) {
      return;
    }
    this.notice.set(null);
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Eliminar el borrador (versión ${record.version})?`,
      message:
        'Se borran sus tramos, montos y categorías. La tarifa vigente no cambia. No se puede deshacer.',
      confirmLabel: 'Eliminar borrador',
      busyLabel: 'Eliminando…',
      tone: 'danger',
      reload: () => void this.reload(),
      action: () =>
        firstValueFrom(
          this.fares.deleteFareTable({ id: record.id, rowVersion: record.rowVersion }),
        ),
    });
    if (confirmed) {
      this.discarded.set(true);
      this.deleted.emit();
    }
  }
}
