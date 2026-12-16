import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { email, form, maxLength, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { CreateUserResponse } from '../../api/models/create-user-response';
import { TenantDetailResponse } from '../../api/models/tenant-detail-response';
import { TenantResponse } from '../../api/models/tenant-response';
import { PlatformTenantsService } from '../../api/services/platform-tenants.service';
import { EditConflict } from '../../shared/forms/concurrency';
import { problemToFormErrors } from '../../shared/forms/problem-details';
import { ConflictNotice } from '../../shared/ui/conflict-notice';
import {
  dialogResult,
  dialogTitleId,
  openPanelDialog,
  whileDialogLocked,
} from '../../shared/ui/dialog';
import { FormErrors } from '../../shared/ui/form-errors';
import { TextField } from '../../shared/ui/text-field';

const NAME_MAX_LENGTH = 120;
const EMAIL_MAX_LENGTH = 254;

type RenameRecord = Pick<TenantDetailResponse, 'id' | 'name' | 'status' | 'version'>;

function renameModel(tenant: RenameRecord) {
  return { name: tenant.name };
}

@Component({
  selector: 'app-tenant-rename-dialog',
  imports: [TextField, FormErrors, ConflictNotice],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">Renombrar la central</h2>
      <app-text-field
        [field]="renameForm.name"
        label="Nombre de la central"
        autocomplete="off"
        hint="El identificador no cambia."
      />
      <app-conflict-notice
        [message]="conflict.message()"
        [notice]="conflict.notice()"
        [reloading]="conflict.reloading()"
        (reload)="conflict.reload()"
      />
      <app-form-errors [form]="renameForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="renameForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="renameForm().submitting()">
          {{ renameForm().submitting() ? 'Guardando…' : 'Guardar nombre' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TenantRenameDialog {
  private readonly tenant = inject<RenameRecord>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<TenantResponse>>(DialogRef);
  private readonly tenants = inject(PlatformTenantsService);
  protected readonly titleId = dialogTitleId();

  protected readonly model = signal(renameModel(this.tenant));
  protected readonly conflict = new EditConflict<RenameRecord, ReturnType<typeof renameModel>>(
    this.tenant,
    this.model,
    renameModel,
    (id) => firstValueFrom(this.tenants.getTenant({ id })),
  );

  protected readonly renameForm = form(this.model, (path) => {
    required(path.name, { message: 'Ingrese el nombre de la central.' });
    maxLength(path.name, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.renameForm, () =>
      whileDialogLocked(this.ref, async () => {
        this.conflict.clear();
        const current = this.conflict.record()!;
        try {
          const saved = await firstValueFrom(
            this.tenants.updateTenant({
              id: current.id,
              body: {
                name: this.model().name.trim(),
                status: current.status,
                version: current.version,
              },
            }),
          );
          this.ref.close(saved);
          return undefined;
        } catch (error) {
          if (this.conflict.capture(error)) {
            return undefined;
          }
          return problemToFormErrors(error, this.renameForm);
        }
      }),
    );
  }
}

export function openTenantRename(
  dialog: Dialog,
  tenant: RenameRecord,
): Promise<TenantResponse | undefined> {
  return dialogResult(
    openPanelDialog<TenantResponse, RenameRecord, TenantRenameDialog>(
      dialog,
      TenantRenameDialog,
      tenant,
    ),
  );
}

export interface TenantAdminDialogData {
  tenantId: string;
  tenantName: string;
}

@Component({
  selector: 'app-tenant-admin-dialog',
  imports: [TextField, FormErrors],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">Agregar administrador</h2>
      <p class="text-sm text-muted">
        Será administrador de <strong class="text-ink">{{ data.tenantName }}</strong> y recibirá una
        contraseña temporal.
      </p>
      <app-text-field [field]="adminForm.fullName" label="Nombre completo" autocomplete="off" />
      <app-text-field
        [field]="adminForm.email"
        label="Correo"
        type="email"
        inputMode="email"
        autocomplete="off"
      />
      <app-form-errors [form]="adminForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="adminForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="adminForm().submitting()">
          {{ adminForm().submitting() ? 'Agregando…' : 'Agregar administrador' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TenantAdminDialog {
  protected readonly data = inject<TenantAdminDialogData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<CreateUserResponse>>(DialogRef);
  private readonly tenants = inject(PlatformTenantsService);
  protected readonly titleId = dialogTitleId();

  protected readonly model = signal({ fullName: '', email: '' });
  protected readonly adminForm = form(this.model, (path) => {
    required(path.fullName, { message: 'Ingrese el nombre del administrador.' });
    maxLength(path.fullName, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
    required(path.email, { message: 'Ingrese el correo del administrador.' });
    email(path.email, { message: 'El correo no es válido.' });
    maxLength(path.email, EMAIL_MAX_LENGTH, { message: 'El correo es demasiado largo.' });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.adminForm, () =>
      whileDialogLocked(this.ref, async () => {
        const value = this.model();
        try {
          const created = await firstValueFrom(
            this.tenants.createTenantAdmin({
              id: this.data.tenantId,
              body: { fullName: value.fullName.trim(), email: value.email.trim() },
            }),
          );
          this.ref.close(created);
          return undefined;
        } catch (error) {
          return problemToFormErrors(error, this.adminForm);
        }
      }),
    );
  }
}

export function openTenantAdmin(
  dialog: Dialog,
  data: TenantAdminDialogData,
): Promise<CreateUserResponse | undefined> {
  return dialogResult(
    openPanelDialog<CreateUserResponse, TenantAdminDialogData, TenantAdminDialog>(
      dialog,
      TenantAdminDialog,
      data,
    ),
  );
}
