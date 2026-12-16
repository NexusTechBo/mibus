import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, maxLength, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { DriverDetailResponse } from '../../../api/models/driver-detail-response';
import { DriversService } from '../../../api/services/drivers.service';
import { EditConflict } from '../../../shared/forms/concurrency';
import { problemToFormErrors } from '../../../shared/forms/problem-details';
import { ConflictNotice } from '../../../shared/ui/conflict-notice';
import { dialogTitleId, whileDialogLocked } from '../../../shared/ui/dialog';
import { FormErrors } from '../../../shared/ui/form-errors';
import { TextField } from '../../../shared/ui/text-field';

function driverModel(driver: DriverDetailResponse | null) {
  return {
    fullName: driver?.fullName ?? '',
    ci: driver?.ci ?? '',
    phone: driver?.phone ?? '',
    licenseNumber: driver?.licenseNumber ?? '',
    licenseCategory: driver?.licenseCategory ?? '',
    licenseExpiresOn: driver?.licenseExpiresOn ?? '',
  };
}

export interface DriverFormData {
  driver: DriverDetailResponse | null;
}

export interface DriverFormResult {
  driver: DriverDetailResponse;
  pin: string | null;
}

const NAME_MAX_LENGTH = 120;
const CODE_MAX_LENGTH = 40;
const CATEGORY_MAX_LENGTH = 20;

@Component({
  selector: 'app-driver-form-dialog',
  imports: [TextField, FormErrors, ConflictNotice],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">
        {{ data.driver ? 'Editar chofer' : 'Registrar chofer' }}
      </h2>
      <app-text-field [field]="driverForm.fullName" label="Nombre completo" autocomplete="off" />
      <div class="grid gap-4 sm:grid-cols-2">
        <app-text-field
          [field]="driverForm.ci"
          label="CI"
          inputMode="text"
          hint="Con el CI y el PIN entra a la app."
        />
        <app-text-field
          [field]="driverForm.phone"
          label="Teléfono"
          type="tel"
          inputMode="tel"
          autocomplete="off"
        />
      </div>
      <div class="grid gap-4 sm:grid-cols-2">
        <app-text-field [field]="driverForm.licenseNumber" label="N.º de licencia" />
        <app-text-field
          [field]="driverForm.licenseCategory"
          label="Categoría"
          autocapitalize="characters"
        />
      </div>
      <app-text-field
        [field]="driverForm.licenseExpiresOn"
        label="Vencimiento de la licencia"
        type="date"
        hint="Con la licencia vencida no puede iniciar turnos."
      />
      @if (!data.driver) {
        <p class="alert-info">
          Al guardar se genera un PIN de 6 dígitos que se muestra una sola vez.
        </p>
      }
      <app-conflict-notice
        [message]="conflict.message()"
        [notice]="conflict.notice()"
        [reloading]="conflict.reloading()"
        (reload)="conflict.reload()"
      />
      <app-form-errors [form]="driverForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="driverForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="driverForm().submitting()">
          {{ driverForm().submitting() ? 'Guardando…' : 'Guardar chofer' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DriverFormDialog {
  protected readonly data = inject<DriverFormData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<DriverFormResult>>(DialogRef);
  private readonly drivers = inject(DriversService);
  protected readonly titleId = dialogTitleId();

  protected readonly model = signal(driverModel(this.data.driver));
  protected readonly conflict = new EditConflict(this.data.driver, this.model, driverModel, (id) =>
    firstValueFrom(this.drivers.getDriver({ id })),
  );

  protected readonly driverForm = form(this.model, (path) => {
    required(path.fullName, { message: 'Ingrese el nombre del chofer.' });
    maxLength(path.fullName, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
    required(path.ci, { message: 'Ingrese el CI.' });
    maxLength(path.ci, CODE_MAX_LENGTH, { message: 'El CI es demasiado largo.' });
    required(path.phone, { message: 'Ingrese el teléfono.' });
    maxLength(path.phone, CODE_MAX_LENGTH, { message: 'El teléfono es demasiado largo.' });
    required(path.licenseNumber, { message: 'Ingrese el número de licencia.' });
    maxLength(path.licenseNumber, CODE_MAX_LENGTH, {
      message: 'El número de licencia es demasiado largo.',
    });
    required(path.licenseCategory, { message: 'Ingrese la categoría de la licencia.' });
    maxLength(path.licenseCategory, CATEGORY_MAX_LENGTH, {
      message: 'La categoría es demasiado larga.',
    });
    required(path.licenseExpiresOn, {
      message: 'Ingrese la fecha de vencimiento de la licencia.',
    });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.driverForm, () =>
      whileDialogLocked(this.ref, async () => {
        this.conflict.clear();
        const value = this.model();
        const body = {
          fullName: value.fullName.trim(),
          ci: value.ci.trim(),
          phone: value.phone.trim(),
          licenseNumber: value.licenseNumber.trim(),
          licenseCategory: value.licenseCategory.trim(),
          licenseExpiresOn: value.licenseExpiresOn,
        };
        try {
          const current = this.conflict.record();
          if (current) {
            const driver = await firstValueFrom(
              this.drivers.updateDriver({
                id: current.id,
                body: { ...body, status: current.status, version: current.version },
              }),
            );
            this.ref.close({ driver, pin: null });
          } else {
            const created = await firstValueFrom(this.drivers.createDriver({ body }));
            this.ref.close({ driver: created.driver, pin: created.pin });
          }
          return undefined;
        } catch (error) {
          if (this.conflict.capture(error)) {
            return undefined;
          }
          return problemToFormErrors(error, this.driverForm);
        }
      }),
    );
  }
}
