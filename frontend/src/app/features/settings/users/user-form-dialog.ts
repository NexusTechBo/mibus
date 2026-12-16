import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { email, form, maxLength, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { CreateUserResponse } from '../../../api/models/create-user-response';
import { UserResponse } from '../../../api/models/user-response';
import { UserRole } from '../../../api/models/user-role';
import { UsersService } from '../../../api/services/users.service';
import { ROLE_LABELS } from '../../../core/auth/roles';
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
import { SelectField, SelectOption } from '../../../shared/ui/select-field';
import { TextField } from '../../../shared/ui/text-field';

const NAME_MAX_LENGTH = 120;
const EMAIL_MAX_LENGTH = 254;

export const TENANT_ROLE_OPTIONS: readonly SelectOption[] = (
  ['TenantAdmin', 'TenantOperator'] as UserRole[]
).map((value) => ({ value, label: ROLE_LABELS[value] }));

function userModel(user: UserResponse | null) {
  return {
    fullName: user?.fullName ?? '',
    email: user?.email ?? '',
    role: (user?.role ?? 'TenantOperator') as string,
  };
}

export interface UserFormData {
  user: UserResponse | null;
  isSelf: boolean;
}

export type UserFormResult =
  { kind: 'created'; response: CreateUserResponse } | { kind: 'updated'; user: UserResponse };

@Component({
  selector: 'app-user-form-dialog',
  imports: [TextField, SelectField, FormErrors, ConflictNotice],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">
        {{ data.user ? 'Editar usuario' : 'Agregar usuario' }}
      </h2>
      <app-text-field [field]="userForm.fullName" label="Nombre completo" autocomplete="off" />
      @if (data.user) {
        <p class="text-sm"><span class="text-muted">Correo:</span> {{ data.user.email }}</p>
      } @else {
        <app-text-field
          [field]="userForm.email"
          label="Correo"
          type="email"
          inputMode="email"
          autocomplete="off"
        />
      }
      @if (data.isSelf) {
        <p class="text-sm text-muted">
          No puede cambiar su propio rol ni deshabilitar su cuenta: pídaselo a otro administrador.
        </p>
      } @else {
        <app-select-field
          [field]="userForm.role"
          label="Rol"
          [options]="roleOptions"
          hint="El operador monitorea, abre y cierra turnos; no administra la flota ni la configuración."
        />
      }
      <app-conflict-notice
        [message]="conflict.message()"
        [notice]="conflict.notice()"
        [reloading]="conflict.reloading()"
        (reload)="conflict.reload()"
      />
      <app-form-errors [form]="userForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="userForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="userForm().submitting()">
          {{
            userForm().submitting()
              ? 'Guardando…'
              : data.user
                ? 'Guardar cambios'
                : 'Agregar usuario'
          }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserFormDialog {
  protected readonly data = inject<UserFormData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<UserFormResult>>(DialogRef);
  private readonly users = inject(UsersService);
  protected readonly titleId = dialogTitleId();
  protected readonly roleOptions = TENANT_ROLE_OPTIONS;

  protected readonly model = signal(userModel(this.data.user));
  protected readonly conflict = new EditConflict<UserResponse, ReturnType<typeof userModel>>(
    this.data.user,
    this.model,
    userModel,
    (id) => firstValueFrom(this.users.getUser({ id })),
  );

  protected readonly userForm = form(this.model, (path) => {
    required(path.fullName, { message: 'Ingrese el nombre.' });
    maxLength(path.fullName, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
    required(path.email, {
      message: 'Ingrese el correo.',
      when: () => this.data.user === null,
    });
    email(path.email, { message: 'El correo no es válido.' });
    maxLength(path.email, EMAIL_MAX_LENGTH, { message: 'El correo es demasiado largo.' });
    required(path.role, { message: 'Elija el rol.' });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.userForm, () =>
      whileDialogLocked(this.ref, async () => {
        this.conflict.clear();
        const value = this.model();
        try {
          const current = this.conflict.record();
          if (current) {
            const user = await firstValueFrom(
              this.users.updateUser({
                id: current.id,
                body: {
                  fullName: value.fullName.trim(),
                  role: this.data.isSelf ? current.role : (value.role as UserRole),
                  status: current.status,
                  version: current.version,
                },
              }),
            );
            this.ref.close({ kind: 'updated', user });
          } else {
            const response = await firstValueFrom(
              this.users.createUser({
                body: {
                  fullName: value.fullName.trim(),
                  email: value.email.trim(),
                  role: value.role as UserRole,
                },
              }),
            );
            this.ref.close({ kind: 'created', response });
          }
          return undefined;
        } catch (error) {
          if (this.conflict.capture(error)) {
            return undefined;
          }
          return problemToFormErrors(error, this.userForm);
        }
      }),
    );
  }
}

export function openUserForm(
  dialog: Dialog,
  data: UserFormData,
): Promise<UserFormResult | undefined> {
  return dialogResult(
    openPanelDialog<UserFormResult, UserFormData, UserFormDialog>(dialog, UserFormDialog, data),
  );
}
