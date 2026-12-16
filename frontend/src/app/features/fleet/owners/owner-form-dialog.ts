import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, maxLength, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { OwnerDetailResponse } from '../../../api/models/owner-detail-response';
import { OwnersService } from '../../../api/services/owners.service';
import { EditConflict } from '../../../shared/forms/concurrency';
import { problemToFormErrors } from '../../../shared/forms/problem-details';
import { ConflictNotice } from '../../../shared/ui/conflict-notice';
import {
  dialogResult,
  dialogTitleId,
  openPanelDialog,
  whileDialogLocked,
} from '../../../shared/ui/dialog';
import { FormErrors } from '../../../shared/ui/form-errors';
import { TextField } from '../../../shared/ui/text-field';

type OwnerFormRecord = Pick<OwnerDetailResponse, 'id' | 'fullName' | 'ci' | 'phone' | 'version'>;

function ownerModel(owner: OwnerFormRecord | null) {
  return { fullName: owner?.fullName ?? '', ci: owner?.ci ?? '', phone: owner?.phone ?? '' };
}

export interface OwnerFormData {
  owner: OwnerFormRecord | null;
}

const NAME_MAX_LENGTH = 120;
const CODE_MAX_LENGTH = 40;

@Component({
  selector: 'app-owner-form-dialog',
  imports: [TextField, FormErrors, ConflictNotice],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">
        {{ data.owner ? 'Editar propietario' : 'Registrar propietario' }}
      </h2>
      <app-text-field [field]="ownerForm.fullName" label="Nombre completo" autocomplete="off" />
      <div class="grid gap-4 sm:grid-cols-2">
        <app-text-field [field]="ownerForm.ci" label="CI (opcional)" />
        <app-text-field
          [field]="ownerForm.phone"
          label="Teléfono (opcional)"
          type="tel"
          inputMode="tel"
          autocomplete="off"
        />
      </div>
      <app-conflict-notice
        [message]="conflict.message()"
        [notice]="conflict.notice()"
        [reloading]="conflict.reloading()"
        (reload)="conflict.reload()"
      />
      <app-form-errors [form]="ownerForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="ownerForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="ownerForm().submitting()">
          {{ ownerForm().submitting() ? 'Guardando…' : 'Guardar propietario' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OwnerFormDialog {
  protected readonly data = inject<OwnerFormData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<OwnerDetailResponse>>(DialogRef);
  private readonly owners = inject(OwnersService);
  protected readonly titleId = dialogTitleId();

  protected readonly model = signal(ownerModel(this.data.owner));
  protected readonly conflict = new EditConflict<OwnerFormRecord, ReturnType<typeof ownerModel>>(
    this.data.owner,
    this.model,
    ownerModel,
    (id) => firstValueFrom(this.owners.getOwner({ id })),
  );

  protected readonly ownerForm = form(this.model, (path) => {
    required(path.fullName, { message: 'Ingrese el nombre del propietario.' });
    maxLength(path.fullName, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
    maxLength(path.ci, CODE_MAX_LENGTH, { message: 'El CI es demasiado largo.' });
    maxLength(path.phone, CODE_MAX_LENGTH, { message: 'El teléfono es demasiado largo.' });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.ownerForm, () =>
      whileDialogLocked(this.ref, async () => {
        this.conflict.clear();
        const value = this.model();
        const body = {
          fullName: value.fullName.trim(),
          ci: value.ci.trim() || null,
          phone: value.phone.trim() || null,
        };
        try {
          const current = this.conflict.record();
          const saved = await firstValueFrom(
            current
              ? this.owners.updateOwner({
                  id: current.id,
                  body: { ...body, version: current.version },
                })
              : this.owners.createOwner({ body }),
          );
          this.ref.close(saved);
          return undefined;
        } catch (error) {
          if (this.conflict.capture(error)) {
            return undefined;
          }
          return problemToFormErrors(error, this.ownerForm);
        }
      }),
    );
  }
}

export function openOwnerForm(
  dialog: Dialog,
  owner: OwnerFormData['owner'],
): Promise<OwnerDetailResponse | undefined> {
  return dialogResult(
    openPanelDialog<OwnerDetailResponse, OwnerFormData, OwnerFormDialog>(dialog, OwnerFormDialog, {
      owner,
    }),
  );
}
