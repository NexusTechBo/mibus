import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, FormField, max, min } from '@angular/forms/signals';
import { Direction } from '../../../api/models/direction';
import { ShiftSummaryResponse } from '../../../api/models/shift-summary-response';
import { ShiftTripResponse } from '../../../api/models/shift-trip-response';
import { ShiftsService } from '../../../api/services/shifts.service';
import { formatLaPaz, formatTimeLaPaz } from '../../../shared/format/date-time';
import { formatKm } from '../../../shared/format/distance';
import { problemMessage } from '../../../shared/forms/problem-details';
import { cumulativeDistances, trimLine } from '../../../shared/geo/geo-measure';
import { LngLat } from '../../../shared/map/geojson';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { MapView } from '../../../shared/map/map-view';
import { dialogTitleId } from '../../../shared/ui/dialog';
import { Pager } from '../../../shared/ui/pager';
import { SelectField, SelectOption } from '../../../shared/ui/select-field';
import { DIRECTION_NAMES } from './route-labels';
import { addPreviewLayers, fitLines, previewCollection } from './route-map';

export interface ImportTripData {
  lineId: string;
  lineCode: string;
  direction: Direction;
}

export interface ImportedTrip {
  coordinates: LngLat[];
  description: string;
}

interface PreviewModel {
  simplify: string;
  trimStart: number;
  trimEnd: number;
}

export const TRIP_SHIFTS_PAGE_SIZE = 20;
export const DEFAULT_SIMPLIFY_M = '10';
export const NO_TRACK_MESSAGE = 'Esta vuelta no tiene recorrido grabado.';
const TRIM_STEP_M = 10;

@Component({
  selector: 'app-import-trip-dialog',
  imports: [FormField, MapView, Pager, SelectField],
  template: `
    <div class="flex flex-col gap-4 p-5">
      <h2 class="text-lg font-bold" [id]="titleId">Importar desde una vuelta</h2>

      @switch (step()) {
        @case ('shifts') {
          <p class="text-sm text-muted">
            1 de 3 · Elija un turno de la línea {{ data.lineCode }}. Use una vuelta de la
            {{ directionName }} en la que el bus siguió el recorrido completo.
          </p>
          @if (shiftsResource.status() === 'error') {
            <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
              <span class="grow">{{ shiftsError() }}</span>
              <button
                type="button"
                class="btn btn-secondary btn-sm"
                (click)="shiftsResource.reload()"
              >
                Reintentar
              </button>
            </div>
          } @else if (shiftsResource.hasValue()) {
            @if (shiftsResource.value().items.length === 0) {
              <p class="text-sm">La línea aún no tiene turnos.</p>
            } @else {
              <ul class="flex max-h-80 flex-col overflow-y-auto" data-testid="shifts">
                @for (shift of shiftsResource.value().items; track shift.id) {
                  <li
                    class="flex items-center justify-between gap-2 border-t border-divider py-2 text-sm first:border-t-0"
                  >
                    <span class="min-w-0">
                      <span class="font-semibold">Bus {{ shift.bus.internalNumber }}</span>
                      · {{ shift.driver.fullName }} · {{ when(shift.startedAt) }} ·
                      {{ tripCount(shift) }}
                    </span>
                    <button
                      type="button"
                      class="btn btn-secondary btn-sm shrink-0"
                      [attr.aria-label]="
                        'Elegir el turno del bus ' +
                        shift.bus.internalNumber +
                        ' del ' +
                        when(shift.startedAt)
                      "
                      (click)="chooseShift(shift)"
                    >
                      Elegir
                    </button>
                  </li>
                }
              </ul>
              <app-pager
                label="Páginas de turnos"
                [page]="shiftsPage()"
                [pageSize]="pageSize"
                [total]="shiftsResource.value().total"
                (pageChange)="shiftsPage.set($event)"
              />
            }
          } @else {
            <p class="text-sm text-muted" role="status">Cargando turnos…</p>
          }
        }
        @case ('trips') {
          <p class="text-sm text-muted">
            2 de 3 · Turno del bus {{ shift()?.bus?.internalNumber }} del
            {{ when(shift()?.startedAt) }}. Elija una vuelta de la {{ directionName }} terminada.
          </p>
          @if (shiftResource.status() === 'error') {
            <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
              <span class="grow">{{ shiftError() }}</span>
              <button
                type="button"
                class="btn btn-secondary btn-sm"
                (click)="shiftResource.reload()"
              >
                Reintentar
              </button>
            </div>
          } @else if (shiftResource.hasValue()) {
            @if (trips().length === 0) {
              <p class="text-sm">
                Este turno no tiene vueltas de la {{ directionName }} terminadas.
              </p>
            } @else {
              <ul class="flex flex-col" data-testid="trips">
                @for (trip of trips(); track trip.id) {
                  <li
                    class="flex items-center justify-between gap-2 border-t border-divider py-2 text-sm first:border-t-0"
                  >
                    <span>
                      <span class="font-semibold">Vuelta {{ trip.sequence }}</span>
                      · {{ time(trip.startedAt) }}–{{ time(trip.endedAt) }} ·
                      {{ km(trip.distanceM) }}
                    </span>
                    <button
                      type="button"
                      class="btn btn-secondary btn-sm shrink-0"
                      [attr.aria-label]="'Elegir la vuelta ' + trip.sequence"
                      (click)="chooseTrip(trip)"
                    >
                      Elegir
                    </button>
                  </li>
                }
              </ul>
            }
          } @else {
            <p class="text-sm text-muted" role="status">Cargando vueltas…</p>
          }
          <button type="button" class="btn-link self-start" (click)="backToShifts()">
            Elegir otro turno
          </button>
        }
        @case ('preview') {
          <p class="text-sm text-muted">
            3 de 3 · Vuelta {{ trip()?.sequence }} del bus {{ shift()?.bus?.internalNumber }}.
            Recorte lo que sobra al inicio o al final (por ejemplo, la entrada a la parada).
          </p>
          <div class="relative h-64 overflow-hidden rounded-card border border-border">
            <app-map-view
              class="absolute inset-0"
              label="Vista previa del recorrido de la vuelta"
              (ready)="previewAdapter.set($event)"
            />
          </div>
          @if (trackResource.status() === 'error') {
            <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
              <span class="grow">{{ trackError() }}</span>
              <button
                type="button"
                class="btn btn-secondary btn-sm"
                (click)="trackResource.reload()"
              >
                Reintentar
              </button>
            </div>
          } @else if (trackResource.isLoading()) {
            <p class="text-sm text-muted" role="status">Cargando el recorrido…</p>
          } @else if (trackResource.hasValue() && full().length < 2) {
            <p class="alert-warning" role="status">{{ noTrackMessage }}</p>
          }
          <div class="grid gap-3 sm:grid-cols-3">
            <app-select-field
              label="Simplificar"
              [field]="previewForm.simplify"
              [options]="simplifyOptions"
            />
            <div class="flex flex-col gap-1.5">
              <label class="field-label" for="recorte-inicio"
                >Recortar el inicio: {{ previewModel().trimStart }} m</label
              >
              <input
                id="recorte-inicio"
                type="range"
                [step]="trimStep"
                [formField]="previewForm.trimStart"
              />
            </div>
            <div class="flex flex-col gap-1.5">
              <label class="field-label" for="recorte-final"
                >Recortar el final: {{ previewModel().trimEnd }} m</label
              >
              <input
                id="recorte-final"
                type="range"
                [step]="trimStep"
                [formField]="previewForm.trimEnd"
              />
            </div>
          </div>
          <div aria-live="polite">
            @if (full().length >= 2) {
              @if (kept().length >= 2) {
                <p class="text-sm font-medium" data-testid="trip-result">
                  Recorrido resultante: {{ km(keptLength()) }} · {{ kept().length }} puntos
                  (grabado: {{ km(fullLength()) }})
                </p>
              } @else {
                <p class="alert-danger" role="alert">
                  Los recortes dejan el recorrido vacío. Recorte menos.
                </p>
              }
            }
          </div>
          <button type="button" class="btn-link self-start" (click)="backToTrips()">
            Elegir otra vuelta
          </button>
        }
      }

      <div class="flex flex-wrap justify-end gap-2">
        <button type="button" class="btn btn-secondary" (click)="ref.close()">Cancelar</button>
        @if (step() === 'preview') {
          <button
            type="button"
            class="btn btn-primary"
            [disabled]="kept().length < 2"
            (click)="replace()"
          >
            Reemplazar el recorrido
          </button>
        }
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImportTripDialog {
  protected readonly data = inject<ImportTripData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<ImportedTrip>>(DialogRef);
  private readonly shifts = inject(ShiftsService);
  protected readonly titleId = dialogTitleId();
  protected readonly directionName = DIRECTION_NAMES[this.data.direction];
  protected readonly pageSize = TRIP_SHIFTS_PAGE_SIZE;
  protected readonly noTrackMessage = NO_TRACK_MESSAGE;
  protected readonly trimStep = TRIM_STEP_M;
  protected readonly km = formatKm;
  protected readonly simplifyOptions: SelectOption[] = [
    { value: '5', label: '5 m (más detalle)' },
    { value: '10', label: '10 m' },
    { value: '20', label: '20 m (menos puntos)' },
  ];

  protected readonly shiftsPage = signal(1);
  protected readonly shift = signal<ShiftSummaryResponse | null>(null);
  protected readonly trip = signal<ShiftTripResponse | null>(null);
  protected readonly step = computed(() =>
    this.trip() ? 'preview' : this.shift() ? 'trips' : 'shifts',
  );
  protected readonly previewAdapter = signal<MapAdapter | null>(null);
  private previewReady = false;
  private fittedKey: string | null = null;

  protected readonly previewModel = signal<PreviewModel>({
    simplify: DEFAULT_SIMPLIFY_M,
    trimStart: 0,
    trimEnd: 0,
  });
  private readonly simplifyM = computed(() => Number(this.previewModel().simplify));

  protected readonly shiftsResource = rxResource({
    params: () => this.shiftsPage(),
    stream: ({ params }) =>
      this.shifts.listShifts({
        lineId: this.data.lineId,
        page: params,
        pageSize: TRIP_SHIFTS_PAGE_SIZE,
      }),
  });

  protected readonly shiftResource = rxResource({
    params: () => this.shift()?.id,
    stream: ({ params }) => this.shifts.getShift({ id: params }),
  });

  protected readonly trackResource = rxResource({
    params: () => {
      const shift = this.shift();
      const trip = this.trip();
      return shift && trip
        ? { shiftId: shift.id, tripId: trip.id, simplifyM: this.simplifyM() }
        : undefined;
    },
    stream: ({ params }) =>
      this.shifts.getShiftTrack({
        id: params.shiftId,
        tripId: params.tripId,
        simplifyM: params.simplifyM,
      }),
  });

  protected readonly trips = computed(() =>
    this.shiftResource.hasValue()
      ? this.shiftResource
          .value()
          .trips.filter((trip) => trip.direction === this.data.direction && trip.endedAt)
          .sort((a, b) => a.sequence - b.sequence)
      : [],
  );
  protected readonly full = computed<LngLat[]>(() => {
    const geometry = this.trackResource.hasValue() ? this.trackResource.value().geometry : null;
    return (geometry?.coordinates ?? []).map(([lng, lat]) => [lng, lat] as LngLat);
  });
  protected readonly fullLength = computed(() => cumulativeDistances(this.full()).at(-1) ?? 0);
  protected readonly maxTrim = computed(
    () => Math.floor(this.fullLength() / TRIM_STEP_M) * TRIM_STEP_M,
  );
  protected readonly previewForm = form(this.previewModel, (path) => {
    min(path.trimStart, 0);
    max(path.trimStart, () => this.maxTrim());
    min(path.trimEnd, 0);
    max(path.trimEnd, () => this.maxTrim());
  });
  protected readonly kept = computed(() => {
    const full = this.full();
    const total = this.fullLength();
    const { trimStart, trimEnd } = this.previewModel();
    if (full.length < 2) {
      return [];
    }
    if (trimStart === 0 && trimEnd === 0) {
      return full;
    }
    const kept = trimLine(full, trimStart, total - trimEnd);
    return kept.length >= 2 ? kept : [];
  });
  protected readonly keptLength = computed(() => cumulativeDistances(this.kept()).at(-1) ?? 0);
  protected readonly shiftsError = computed(() => problemMessage(this.shiftsResource.error()));
  protected readonly shiftError = computed(() => problemMessage(this.shiftResource.error()));
  protected readonly trackError = computed(() => problemMessage(this.trackResource.error()));

  constructor() {
    effect(() => {
      const adapter = this.previewAdapter();
      if (!adapter) {
        return;
      }
      if (!this.previewReady) {
        addPreviewLayers(adapter);
        this.previewReady = true;
      }
      const full = this.full();
      adapter.setSource('import-preview', previewCollection(full, this.kept()));
      const key = this.trackResource.hasValue() ? `${this.trip()?.id}:${this.simplifyM()}` : null;
      if (key && full.length >= 2 && key !== this.fittedKey) {
        this.fittedKey = key;
        untracked(() => fitLines(adapter, [full]));
      }
    });
    effect(() => {
      const max = this.maxTrim();
      if (!this.trackResource.hasValue()) {
        return;
      }
      untracked(() =>
        this.previewModel.update((model) =>
          model.trimStart > max || model.trimEnd > max
            ? {
                ...model,
                trimStart: Math.min(model.trimStart, max),
                trimEnd: Math.min(model.trimEnd, max),
              }
            : model,
        ),
      );
    });
  }

  protected when(value: string | null | undefined): string {
    return value ? formatLaPaz(value) : '';
  }

  protected time(value: string | null): string {
    return value ? formatTimeLaPaz(value) : '';
  }

  protected tripCount(shift: ShiftSummaryResponse): string {
    return shift.tripCount === 1 ? '1 vuelta' : `${shift.tripCount} vueltas`;
  }

  protected chooseShift(shift: ShiftSummaryResponse): void {
    this.shift.set(shift);
  }

  protected chooseTrip(trip: ShiftTripResponse): void {
    this.previewModel.set({ simplify: DEFAULT_SIMPLIFY_M, trimStart: 0, trimEnd: 0 });
    this.fittedKey = null;
    this.trip.set(trip);
  }

  protected backToShifts(): void {
    this.backToTrips();
    this.shift.set(null);
  }

  protected backToTrips(): void {
    this.trip.set(null);
    this.previewAdapter.set(null);
    this.previewReady = false;
  }

  protected replace(): void {
    const kept = this.kept();
    const shift = this.shift();
    const trip = this.trip();
    if (kept.length < 2 || !shift || !trip) {
      return;
    }
    this.ref.close({
      coordinates: kept,
      description: `Se importó la vuelta ${trip.sequence} del bus ${shift.bus.internalNumber} (${formatLaPaz(trip.startedAt)}).`,
    });
  }
}
