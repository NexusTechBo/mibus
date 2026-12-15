import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { apply, form, submit } from '@angular/forms/signals';
import { newPasswordSchema, PASSWORD_MIN_LENGTH } from '../../../shared/forms/password-rules';
import { problemToFormErrors } from '../../../shared/forms/problem-details';
import { FormErrors } from '../../../shared/ui/form-errors';
import { TextField } from '../../../shared/ui/text-field';
import { LoginFlow } from './login-flow';

@Component({
  selector: 'app-initial-password-step',
  imports: [TextField, FormErrors],
  template: `
    <form class="flex flex-col gap-4" novalidate (submit)="onSubmit($event)">
      <div class="flex flex-col gap-1">
        <h2 class="text-xl font-bold">Cree su contraseña</h2>
        <p class="text-sm text-muted">
          Ingresó con una contraseña temporal. Elija una contraseña propia de al menos
          {{ minLength }} caracteres.
        </p>
      </div>
      <input
        type="email"
        class="sr-only"
        tabindex="-1"
        aria-hidden="true"
        autocomplete="username"
        [value]="flow.email()"
        readonly
      />
      <app-text-field
        [field]="passwordForm.newPassword"
        label="Nueva contraseña"
        type="password"
        autocomplete="new-password"
      />
      <app-text-field
        [field]="passwordForm.confirmPassword"
        label="Repita la nueva contraseña"
        type="password"
        autocomplete="new-password"
      />
      <app-form-errors [form]="passwordForm" />
      <button type="submit" class="btn btn-primary" [disabled]="passwordForm().submitting()">
        {{ passwordForm().submitting() ? 'Guardando…' : 'Guardar contraseña' }}
      </button>
      <button type="button" class="btn-link self-center" (click)="flow.restart()">
        Volver a iniciar sesión
      </button>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InitialPasswordStep {
  protected readonly flow = inject(LoginFlow);
  protected readonly minLength = PASSWORD_MIN_LENGTH;

  protected readonly model = signal({ newPassword: '', confirmPassword: '' });
  protected readonly passwordForm = form(this.model, (path) => {
    apply(
      path,
      newPasswordSchema(() => this.flow.email()),
    );
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.passwordForm, async () => {
      try {
        await this.flow.submitInitialPassword(this.model().newPassword);
        return undefined;
      } catch (error) {
        return problemToFormErrors(error, this.passwordForm);
      }
    });
  }
}
