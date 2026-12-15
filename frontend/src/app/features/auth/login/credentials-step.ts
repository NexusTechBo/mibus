import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { email, form, maxLength, required, submit } from '@angular/forms/signals';
import { problemToFormErrors } from '../../../shared/forms/problem-details';
import { FormErrors } from '../../../shared/ui/form-errors';
import { TextField } from '../../../shared/ui/text-field';
import { LoginFlow } from './login-flow';

@Component({
  selector: 'app-credentials-step',
  imports: [TextField, FormErrors],
  template: `
    <form class="flex flex-col gap-4" novalidate (submit)="onSubmit($event)">
      <h2 class="text-xl font-bold">Iniciar sesión</h2>
      <app-text-field
        [field]="credentialsForm.email"
        label="Correo"
        type="email"
        autocomplete="username"
        inputMode="email"
        autocapitalize="off"
      />
      <app-text-field
        [field]="credentialsForm.password"
        label="Contraseña"
        type="password"
        autocomplete="current-password"
      />
      <app-form-errors [form]="credentialsForm" />
      <button type="submit" class="btn btn-primary" [disabled]="credentialsForm().submitting()">
        {{ credentialsForm().submitting() ? 'Ingresando…' : 'Ingresar' }}
      </button>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CredentialsStep {
  private readonly flow = inject(LoginFlow);

  protected readonly model = signal({ email: this.flow.email(), password: '' });
  protected readonly credentialsForm = form(this.model, (path) => {
    required(path.email, { message: 'Ingrese el correo.' });
    email(path.email, { message: 'Ingrese un correo válido.' });
    maxLength(path.email, 254, { message: 'El correo es demasiado largo.' });
    required(path.password, { message: 'Ingrese la contraseña.' });
    maxLength(path.password, 128, {
      message: 'La contraseña no puede tener más de 128 caracteres.',
    });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.credentialsForm, async () => {
      const { email: address, password } = this.model();
      try {
        await this.flow.submitCredentials(address, password);
        return undefined;
      } catch (error) {
        return problemToFormErrors(error, this.credentialsForm);
      }
    });
  }
}
