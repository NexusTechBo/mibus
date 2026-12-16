import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { BusResponse } from '../../api/models/bus-response';
import { Direction } from '../../api/models/direction';
import { DriverResponse } from '../../api/models/driver-response';
import { ShiftDetailResponse } from '../../api/models/shift-detail-response';
import { BusesService } from '../../api/services/buses.service';
import { DriversService } from '../../api/services/drivers.service';
import { ShiftsService } from '../../api/services/shifts.service';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { daysUntil, laPazToday } from '../../shared/format/date-time';
import { DIRECTION_LABELS } from '../../shared/format/direction';
import { problemToFormErrors } from '../../shared/forms/problem-details';
import { debouncedSearch } from '../../shared/ui/debounced';
import {
  dialogResult,
  dialogTitleId,
  openPanelDialog,
  whileDialogLocked,
} from '../../shared/ui/dialog';
import { FormErrors } from '../../shared/ui/form-errors';
import { SelectField, SelectOption } from '../../shared/ui/select-field';

export interface StartShiftData {
  lineId: string | null;
}

const DIRECTION_OPTIONS: readonly SelectOption[] = (['Outbound', 'Inbound'] as Direction[]).map(
  (value) => ({ value, label: DIRECTION_LABELS[value] }),
);

const PICKER_PAGE_SIZE = 20;

function withChosen<T extends { id: string }>(found: readonly T[], chosen: T | null): T[] {
  return chosen && !found.some((item) => item.id === chosen.id) ? [chosen, ...found] : [...found];
}

const NAME_ORDER = new Intl.Collator('es');
const INTERNAL_NUMBER_ORDER = new Intl.Collator('es', { numeric: true });

@Component({
  selector: 'app-start-shift-dialog',
  imports: [SelectField, FormErrors],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">Abrir turno</h2>
      <p class="text-sm text-muted">
        Abra un turno por un chofer que no puede hacerlo desde la app. Valen las mismas reglas: la
        licencia vigente, el bus en servicio y la ruta publicada.
      </p>
      <label class="flex flex-col gap-1.5">
        <span class="field-label">Línea</span>
        <select class="field-input" (change)="changeLine($any($event.target).value)">
          @for (line of lines.lines(); track line.id) {
            <option [value]="line.id" [selected]="line.id === lineId()">
              {{ line.code }} · {{ line.name }}
            </option>
          }
        </select>
      </label>
      <label class="flex flex-col gap-1.5">
        <span class="field-label">Buscar bus</span>
        <input
          type="search"
          class="field-input"
          placeholder="Interno o placa"
          autocomplete="off"
          [value]="busSearch()"
          (input)="busSearch.set($any($event.target).value)"
        />
      </label>
      <app-select-field
        [field]="shiftForm.busId"
        label="Bus"
        placeholder="Elija el bus"
        [options]="busOptions()"
        [hint]="busHint()"
      />
      <label class="flex flex-col gap-1.5">
        <span class="field-label">Buscar chofer</span>
        <input
          type="search"
          class="field-input"
          placeholder="Nombre o CI"
          autocomplete="off"
          [value]="driverSearch()"
          (input)="driverSearch.set($any($event.target).value)"
        />
      </label>
      <app-select-field
        [field]="shiftForm.driverId"
        label="Chofer"
        placeholder="Elija el chofer"
        [options]="driverOptions()"
        [hint]="driverHint()"
      />
      <app-select-field [field]="shiftForm.direction" label="Sentido" [options]="directions" />
      <app-form-errors [form]="shiftForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="shiftForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="shiftForm().submitting()">
          {{ shiftForm().submitting() ? 'Abriendo…' : 'Abrir turno' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StartShiftDialog {
  protected readonly data = inject<StartShiftData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<ShiftDetailResponse>>(DialogRef);
  protected readonly lines = inject(LineSelectionStore);
  private readonly shifts = inject(ShiftsService);
  private readonly buses = inject(BusesService);
  private readonly drivers = inject(DriversService);
  protected readonly titleId = dialogTitleId();
  protected readonly directions = DIRECTION_OPTIONS;

  protected readonly lineId = signal(this.data.lineId ?? this.lines.selectedLineId() ?? '');

  protected readonly busSearch = signal('');
  protected readonly driverSearch = signal('');
  private readonly busQuery = debouncedSearch(this.busSearch);
  private readonly driverQuery = debouncedSearch(this.driverSearch);

  private readonly busesResource = rxResource({
    params: () =>
      this.lineId() ? { lineId: this.lineId(), q: this.busQuery() || undefined } : undefined,
    stream: ({ params }) =>
      this.buses.listBuses({ ...params, status: 'Active', page: 1, pageSize: PICKER_PAGE_SIZE }),
  });

  private readonly driversResource = rxResource({
    params: () => ({ q: this.driverQuery() || undefined }),
    stream: ({ params }) =>
      this.drivers.listDrivers({
        ...params,
        status: 'Active',
        page: 1,
        pageSize: PICKER_PAGE_SIZE,
      }),
  });

  private readonly foundBuses = computed(() =>
    this.busesResource.hasValue() ? this.busesResource.value().items : [],
  );
  private readonly foundDrivers = computed(() =>
    this.driversResource.hasValue() ? this.driversResource.value().items : [],
  );

  private readonly chosenBus = linkedSignal<
    { id: string; found: readonly BusResponse[] },
    BusResponse | null
  >({
    source: () => ({ id: this.model().busId, found: this.foundBuses() }),
    computation: ({ id, found }, previous) =>
      found.find((bus) => bus.id === id) ?? (previous?.value?.id === id ? previous.value : null),
  });

  private readonly chosenDriver = linkedSignal<
    { id: string; found: readonly DriverResponse[] },
    DriverResponse | null
  >({
    source: () => ({ id: this.model().driverId, found: this.foundDrivers() }),
    computation: ({ id, found }, previous) =>
      found.find((driver) => driver.id === id) ??
      (previous?.value?.id === id ? previous.value : null),
  });

  protected readonly busOptions = computed<SelectOption[]>(() =>
    withChosen(this.foundBuses(), this.chosenBus())
      .sort((a, b) => INTERNAL_NUMBER_ORDER.compare(a.internalNumber, b.internalNumber))
      .map((bus) => ({
        value: bus.id,
        label: bus.activeShift
          ? `${bus.internalNumber} · ${bus.plate} (en turno con ${bus.activeShift.driverName})`
          : `${bus.internalNumber} · ${bus.plate}`,
        disabled: bus.activeShift !== null,
      })),
  );

  protected readonly driverOptions = computed<SelectOption[]>(() => {
    const today = laPazToday();
    return withChosen(this.foundDrivers(), this.chosenDriver())
      .sort((a, b) => NAME_ORDER.compare(a.fullName, b.fullName))
      .map((driver) => {
        const expired = (daysUntil(driver.licenseExpiresOn, today) ?? 0) < 0;
        return {
          value: driver.id,
          label: expired ? `${driver.fullName} (licencia vencida)` : driver.fullName,
          disabled: expired,
        };
      });
  });

  protected readonly busHint = computed(() => {
    if (this.busesResource.isLoading()) {
      return 'Buscando buses…';
    }
    if (this.busesResource.status() === 'error') {
      return 'No se pudieron cargar los buses. Cierre y vuelva a abrir el formulario.';
    }
    if (!this.busesResource.hasValue()) {
      return null;
    }
    const { items, total } = this.busesResource.value();
    if (total === 0) {
      return this.busQuery()
        ? 'Ningún bus en servicio coincide con la búsqueda.'
        : 'La línea no tiene buses en servicio.';
    }
    return total > items.length
      ? `Se muestran ${items.length} de ${total} buses. Escriba el interno o la placa para encontrar otro.`
      : null;
  });

  protected readonly driverHint = computed(() => {
    if (this.driversResource.isLoading()) {
      return 'Buscando choferes…';
    }
    if (this.driversResource.status() === 'error') {
      return 'No se pudieron cargar los choferes. Cierre y vuelva a abrir el formulario.';
    }
    if (!this.driversResource.hasValue()) {
      return null;
    }
    const { items, total } = this.driversResource.value();
    if (total === 0) {
      return this.driverQuery()
        ? 'Ningún chofer activo coincide con la búsqueda.'
        : 'No hay choferes activos.';
    }
    return total > items.length
      ? `Se muestran ${items.length} de ${total} choferes. Escriba el nombre o el CI para encontrar otro.`
      : null;
  });

  protected readonly model = signal({ busId: '', driverId: '', direction: 'Outbound' as string });

  protected readonly shiftForm = form(this.model, (path) => {
    required(path.busId, { message: 'Seleccione el bus.' });
    required(path.driverId, { message: 'Seleccione el chofer.' });
    required(path.direction, { message: 'Seleccione el sentido.' });
  });

  protected changeLine(lineId: string): void {
    this.lineId.set(lineId);
    this.busSearch.set('');
    this.model.update((value) => ({ ...value, busId: '' }));
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.shiftForm, () =>
      whileDialogLocked(this.ref, async () => {
        const value = this.model();
        try {
          const shift = await firstValueFrom(
            this.shifts.startShift({
              body: {
                busId: value.busId,
                driverId: value.driverId,
                direction: value.direction as Direction,
              },
            }),
          );
          this.ref.close(shift);
          return undefined;
        } catch (error) {
          const driver = { fieldTree: this.shiftForm.driverId };
          const bus = { fieldTree: this.shiftForm.busId };
          return problemToFormErrors(error, this.shiftForm, {
            'license-expired': driver,
            'driver-unavailable': driver,
            'driver-in-shift': driver,
            'bus-unavailable': bus,
            'bus-in-shift': bus,
            'no-published-route': { fieldTree: this.shiftForm.direction },
          });
        }
      }),
    );
  }
}

export function openStartShift(
  dialog: Dialog,
  lineId: string | null,
): Promise<ShiftDetailResponse | undefined> {
  return dialogResult(
    openPanelDialog<ShiftDetailResponse, StartShiftData, StartShiftDialog>(
      dialog,
      StartShiftDialog,
      { lineId },
    ),
  );
}
