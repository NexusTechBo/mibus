import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, max, maxLength, min, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { BusResponse } from '../../../api/models/bus-response';
import { BusStatus } from '../../../api/models/bus-status';
import { VehicleType } from '../../../api/models/vehicle-type';
import { BusesService } from '../../../api/services/buses.service';
import { OwnersService } from '../../../api/services/owners.service';
import { LineSelectionStore } from '../../../core/lines/line-selection.store';
import { EditConflict } from '../../../shared/forms/concurrency';
import { problemToFormErrors } from '../../../shared/forms/problem-details';
import { ConflictNotice } from '../../../shared/ui/conflict-notice';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../../shared/paging/all-pages';
import { dialogTitleId, whileDialogLocked } from '../../../shared/ui/dialog';
import { FormErrors } from '../../../shared/ui/form-errors';
import { NumberField } from '../../../shared/ui/number-field';
import { SelectField, SelectOption } from '../../../shared/ui/select-field';
import { TextField } from '../../../shared/ui/text-field';
import { VEHICLE_TYPE_OPTIONS } from '../fleet-labels';

function busModel(bus: BusResponse | null, defaultLineId: string | null) {
  return {
    lineId: bus?.lineId ?? defaultLineId ?? '',
    internalNumber: bus?.internalNumber ?? '',
    plate: bus?.plate ?? '',
    vehicleType: (bus?.vehicleType ?? 'Micro') as string,
    capacity: bus?.capacity ?? 30,
    ownerId: bus?.ownerId ?? '',
    status: (bus?.status ?? 'Active') as string,
  };
}

export interface BusFormData {
  bus: BusResponse | null;
  defaultLineId: string | null;
}

export const MIN_CAPACITY = 1;
export const MAX_CAPACITY = 100;
const CODE_MAX_LENGTH = 20;

const INITIAL_STATUS_OPTIONS: readonly SelectOption[] = [
  { value: 'Active', label: 'Activo' },
  { value: 'Workshop', label: 'En taller' },
];

@Component({
  selector: 'app-bus-form-dialog',
  imports: [TextField, SelectField, NumberField, FormErrors, ConflictNotice],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">
        {{ data.bus ? 'Editar bus ' + data.bus.internalNumber : 'Registrar bus' }}
      </h2>
      <app-select-field
        [field]="busForm.lineId"
        label="Línea"
        placeholder="Elija la línea"
        [options]="lineOptions()"
      />
      <div class="grid gap-4 sm:grid-cols-2">
        <app-text-field
          [field]="busForm.internalNumber"
          label="N.º interno"
          autocapitalize="characters"
        />
        <app-text-field [field]="busForm.plate" label="Placa" autocapitalize="characters" />
      </div>
      <div class="grid gap-4 sm:grid-cols-2">
        <app-select-field
          [field]="busForm.vehicleType"
          label="Tipo de vehículo"
          [options]="vehicleTypes"
        />
        <app-number-field [field]="busForm.capacity" label="Capacidad (pasajeros)" />
      </div>
      <app-select-field
        [field]="busForm.ownerId"
        label="Propietario"
        placeholder="Sin propietario"
        [options]="ownerOptions()"
        [hint]="ownersHint()"
      />
      @if (!data.bus) {
        <app-select-field
          [field]="busForm.status"
          label="Estado inicial"
          [options]="initialStatuses"
        />
        <p class="alert-info">El bus aparece en el mapa en cuanto un chofer inicia turno con él.</p>
      }
      <app-conflict-notice
        [message]="conflict.message()"
        [notice]="conflict.notice()"
        [reloading]="conflict.reloading()"
        (reload)="conflict.reload()"
      />
      <app-form-errors [form]="busForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="busForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="busForm().submitting()">
          {{ busForm().submitting() ? 'Guardando…' : 'Guardar bus' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BusFormDialog {
  protected readonly data = inject<BusFormData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<BusResponse>>(DialogRef);
  private readonly buses = inject(BusesService);
  private readonly owners = inject(OwnersService);
  private readonly lines = inject(LineSelectionStore);
  protected readonly titleId = dialogTitleId();
  protected readonly vehicleTypes = VEHICLE_TYPE_OPTIONS;
  protected readonly initialStatuses = INITIAL_STATUS_OPTIONS;

  private readonly ownersResource = rxResource({
    stream: () =>
      fetchAllPages((page) => this.owners.listOwners({ page, pageSize: MAX_PAGE_SIZE })),
  });

  protected readonly lineOptions = computed<SelectOption[]>(() => {
    const options = this.lines
      .lines()
      .map((line) => ({ value: line.id, label: `${line.code} · ${line.name}` }));
    const bus = this.conflict.record();
    if (bus && !options.some((option) => option.value === bus.lineId)) {
      options.unshift({ value: bus.lineId, label: `${bus.lineCode} (inactiva)` });
    }
    return options;
  });

  protected readonly ownerOptions = computed<SelectOption[]>(() => {
    const owners = this.ownersResource.hasValue() ? this.ownersResource.value() : [];
    const options = owners.map((owner) => ({
      value: owner.id,
      label: owner.ci ? `${owner.fullName} · CI ${owner.ci}` : owner.fullName,
    }));
    const bus = this.conflict.record();
    if (bus?.ownerId && !options.some((option) => option.value === bus.ownerId)) {
      options.unshift({ value: bus.ownerId, label: bus.ownerName ?? 'Propietario actual' });
    }
    return options;
  });

  protected readonly ownersHint = computed(() => {
    if (this.ownersResource.isLoading()) {
      return 'Cargando propietarios…';
    }
    if (this.ownersResource.status() === 'error') {
      return 'No se pudieron cargar los propietarios. Cierre y vuelva a abrir el formulario.';
    }
    return this.ownerOptions().length === 0
      ? 'Aún no hay propietarios. Puede registrarlos en la pestaña Propietarios.'
      : null;
  });

  protected readonly model = signal(busModel(this.data.bus, this.data.defaultLineId));
  protected readonly conflict = new EditConflict(
    this.data.bus,
    this.model,
    (bus) => busModel(bus, null),
    (id) => firstValueFrom(this.buses.getBus({ id })),
  );

  protected readonly busForm = form(this.model, (path) => {
    required(path.lineId, { message: 'Seleccione la línea del bus.' });
    required(path.internalNumber, { message: 'Ingrese el número interno.' });
    maxLength(path.internalNumber, CODE_MAX_LENGTH, {
      message: `El número interno no puede tener más de ${CODE_MAX_LENGTH} caracteres.`,
    });
    required(path.plate, { message: 'Ingrese la placa.' });
    maxLength(path.plate, CODE_MAX_LENGTH, {
      message: `La placa no puede tener más de ${CODE_MAX_LENGTH} caracteres.`,
    });
    required(path.vehicleType, { message: 'Elija el tipo de vehículo.' });
    required(path.capacity, { message: 'Ingrese la capacidad.' });
    min(path.capacity, MIN_CAPACITY, {
      message: `La capacidad debe estar entre ${MIN_CAPACITY} y ${MAX_CAPACITY} pasajeros.`,
    });
    max(path.capacity, MAX_CAPACITY, {
      message: `La capacidad debe estar entre ${MIN_CAPACITY} y ${MAX_CAPACITY} pasajeros.`,
    });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.busForm, () =>
      whileDialogLocked(this.ref, async () => {
        this.conflict.clear();
        const value = this.model();
        const body = {
          lineId: value.lineId,
          internalNumber: value.internalNumber.trim(),
          plate: value.plate.trim(),
          vehicleType: value.vehicleType as VehicleType,
          capacity: value.capacity,
          ownerId: value.ownerId === '' ? null : value.ownerId,
          status: value.status as BusStatus,
        };
        const current = this.conflict.record();
        try {
          const saved = await firstValueFrom(
            current
              ? this.buses.updateBus({
                  id: current.id,
                  body: { ...body, version: current.version },
                })
              : this.buses.createBus({ body }),
          );
          this.ref.close(saved);
          return undefined;
        } catch (error) {
          if (this.conflict.capture(error)) {
            return undefined;
          }
          return problemToFormErrors(error, this.busForm, {
            'bus-in-shift': { fieldTree: this.busForm.lineId },
          });
        }
      }),
    );
  }
}
