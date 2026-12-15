import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { apply, form, maxLength, required, submit, validate } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../../api/services/auth.service';
import { SessionStore } from '../../core/auth/session.store';
import { newPasswordSchema, PASSWORD_MAX_LENGTH } from '../../shared/forms/password-rules';
import { problemToFormErrors } from '../../shared/forms/problem-details';
import { FormErrors } from '../../shared/ui/form-errors';
import { TextField } from '../../shared/ui/text-field';

export const PASSWORD_CHANGED_MESSAGE =
  'Contraseña actualizada. Se cerraron las sesiones abiertas en otros dispositivos.';

const EMPTY_MODEL = { currentPassword: '', newPassword: '', confirmPassword: '' };

@Component({
  selector: 'app-change-password-form',
  imports: [TextField, FormErrors],
  template: `
    <form class="flex max-w-md flex-col gap-4" novalidate (submit)="onSubmit($event)">
      <input
        type="email"
        class="sr-only"
        tabindex="-1"
        aria-hidden="true"
        autocomplete="username"
        [value]="session.user()?.email ?? ''"
        readonly
      />
      <app-text-field
        [field]="passwordForm.currentPassword"
        label="Contraseña actual"
        type="password"
        autocomplete="current-password"
      />
      <app-text-field
        [field]="passwordForm.newPassword"
        label="Nueva contraseña"
        type="password"
        autocomplete="new-password"
        hint="Al menos 10 caracteres y distinta de su correo."
      />
      <app-text-field
        [field]="passwordForm.confirmPassword"
        label="Repita la nueva contraseña"
        type="password"
        autocomplete="new-password"
      />
      <app-form-errors [form]="passwordForm" />
      <div aria-live="polite">
        @if (saved()) {
          <div class="alert-info" role="status">{{ savedMessage }}</div>
        }
      </div>
      <button
        type="submit"
        class="btn btn-primary self-start"
        [disabled]="passwordForm().submitting()"
      >
        {{ passwordForm().submitting() ? 'Guardando…' : 'Cambiar contraseña' }}
      </button>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ChangePasswordForm {
  private readonly auth = inject(AuthService);
  protected readonly session = inject(SessionStore);
  protected readonly savedMessage = PASSWORD_CHANGED_MESSAGE;
  protected readonly saved = signal(false);

  protected readonly model = signal({ ...EMPTY_MODEL });
  protected readonly passwordForm = form(this.model, (path) => {
    required(path.currentPassword, { message: 'Ingrese la contraseña actual.' });
    maxLength(path.currentPassword, PASSWORD_MAX_LENGTH, {
      message: `La contraseña no puede tener más de ${PASSWORD_MAX_LENGTH} caracteres.`,
    });
    apply(
      path,
      newPasswordSchema(() => this.session.user()?.email ?? ''),
    );
    validate(path.newPassword, ({ value, valueOf }) =>
      value() !== '' && value() === valueOf(path.currentPassword)
        ? {
            kind: 'same-as-current',
            message: 'La nueva contraseña debe ser distinta de la actual.',
          }
        : undefined,
    );
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    this.saved.set(false);
    void submit(this.passwordForm, async () => {
      const { currentPassword, newPassword } = this.model();
      try {
        await firstValueFrom(this.auth.changePassword({ body: { currentPassword, newPassword } }));
      } catch (error) {
        return problemToFormErrors(error, this.passwordForm, {
          'invalid-credentials': {
            fieldTree: this.passwordForm.currentPassword,
            message: 'La contraseña actual no es correcta.',
          },
        });
      }
      this.model.set({ ...EMPTY_MODEL });
      this.passwordForm().reset();
      this.saved.set(true);
      return undefined;
    });
  }
}
