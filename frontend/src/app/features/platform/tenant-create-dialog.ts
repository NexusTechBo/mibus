import { Dialog, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { email, form, maxLength, pattern, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { CreateTenantResponse } from '../../api/models/create-tenant-response';
import { PlatformTenantsService } from '../../api/services/platform-tenants.service';
import {
  problemMessage,
  problemToFormErrors,
  readProblem,
  SERVER_ERROR_KIND,
} from '../../shared/forms/problem-details';
import {
  dialogResult,
  dialogTitleId,
  openPanelDialog,
  whileDialogLocked,
} from '../../shared/ui/dialog';
import { FormErrors } from '../../shared/ui/form-errors';
import { TextField } from '../../shared/ui/text-field';
import { SLUG_MAX_LENGTH, SLUG_PATTERN, slugify } from './slug';

const NAME_MAX_LENGTH = 120;
const EMAIL_MAX_LENGTH = 254;

@Component({
  selector: 'app-tenant-create-dialog',
  imports: [TextField, FormErrors],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">Nueva central</h2>
      <app-text-field
        [field]="tenantForm.name"
        label="Nombre de la central"
        autocomplete="off"
        placeholder="Sindicato Mixto de Transporte…"
      />
      <app-text-field
        [field]="tenantForm.slug"
        label="Identificador"
        autocomplete="off"
        [monospace]="true"
        hint="Se sugiere a partir del nombre. Solo minúsculas, números y guiones. No se puede cambiar después."
      />
      <fieldset class="flex flex-col gap-4 rounded-card border border-divider p-4">
        <legend class="px-1 text-sm font-semibold">Administrador inicial</legend>
        <app-text-field
          [field]="tenantForm.admin.fullName"
          label="Nombre completo"
          autocomplete="off"
        />
        <app-text-field
          [field]="tenantForm.admin.email"
          label="Correo"
          type="email"
          inputMode="email"
          autocomplete="off"
          hint="Recibirá una contraseña temporal y configurará la verificación en dos pasos al entrar."
        />
      </fieldset>
      <app-form-errors [form]="tenantForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="tenantForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="tenantForm().submitting()">
          {{ tenantForm().submitting() ? 'Creando…' : 'Crear central' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TenantCreateDialog {
  protected readonly ref = inject<DialogRef<CreateTenantResponse>>(DialogRef);
  private readonly tenants = inject(PlatformTenantsService);
  protected readonly titleId = dialogTitleId();

  protected readonly model = signal({ name: '', slug: '', admin: { fullName: '', email: '' } });

  protected readonly tenantForm = form(this.model, (path) => {
    required(path.name, { message: 'Ingrese el nombre de la central.' });
    maxLength(path.name, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
    required(path.slug, { message: 'Ingrese el identificador de la central.' });
    maxLength(path.slug, SLUG_MAX_LENGTH, {
      message: `El identificador no puede tener más de ${SLUG_MAX_LENGTH} caracteres.`,
    });
    pattern(path.slug, SLUG_PATTERN, {
      message: 'Use solo minúsculas, números y guiones entre palabras.',
    });
    required(path.admin.fullName, { message: 'Ingrese el nombre del administrador.' });
    maxLength(path.admin.fullName, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
    required(path.admin.email, { message: 'Ingrese el correo del administrador.' });
    email(path.admin.email, { message: 'El correo no es válido.' });
    maxLength(path.admin.email, EMAIL_MAX_LENGTH, { message: 'El correo es demasiado largo.' });
  });

  constructor() {
    effect(() => {
      const { name, slug } = this.model();
      if (this.tenantForm.slug().dirty()) {
        return;
      }
      const suggested = slugify(name);
      if (suggested !== slug) {
        this.model.update((current) => ({ ...current, slug: suggested }));
      }
    });
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.tenantForm, () =>
      whileDialogLocked(this.ref, async () => {
        const value = this.model();
        try {
          const created = await firstValueFrom(
            this.tenants.createTenant({
              body: {
                name: value.name.trim(),
                slug: value.slug.trim(),
                admin: { fullName: value.admin.fullName.trim(), email: value.admin.email.trim() },
              },
            }),
          );
          this.ref.close(created);
          return undefined;
        } catch (error) {
          const problem = readProblem(error);
          if (problem?.type === 'duplicate' && problem.field === 'email') {
            return [
              {
                kind: SERVER_ERROR_KIND,
                message: problemMessage(error),
                fieldTree: this.tenantForm.admin.email,
              },
            ];
          }
          return problemToFormErrors(error, this.tenantForm);
        }
      }),
    );
  }
}

export function openTenantCreate(dialog: Dialog): Promise<CreateTenantResponse | undefined> {
  return dialogResult(
    openPanelDialog<CreateTenantResponse, null, TenantCreateDialog>(
      dialog,
      TenantCreateDialog,
      null,
    ),
  );
}
