import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { apply, applyWhen, form, required, submit, validate } from '@angular/forms/signals';
import { problemToFormErrors } from '../../../shared/forms/problem-details';
import {
  normalizeTotp,
  totpCodeSchema,
  WRONG_CODE_MESSAGE,
} from '../../../shared/forms/totp-rules';
import { FormErrors } from '../../../shared/ui/form-errors';
import { TextField } from '../../../shared/ui/text-field';
import { LoginFlow } from './login-flow';

export const RECOVERY_CODE_LENGTH = 10;

export function normalizeRecoveryCode(code: string): string {
  return code.replace(/[\s-]+/g, '').toUpperCase();
}

@Component({
  selector: 'app-mfa-step',
  imports: [TextField, FormErrors],
  template: `
    <form class="flex flex-col gap-4" novalidate (submit)="onSubmit($event)">
      <div class="flex flex-col gap-1">
        <h2 class="text-xl font-bold">Verificación en dos pasos</h2>
        <p class="text-sm text-muted">
          @if (useRecoveryCode()) {
            Ingrese uno de sus códigos de recuperación. Cada código se puede usar una sola vez.
          } @else {
            Ingrese el código de 6 dígitos que muestra su aplicación de autenticación.
          }
        </p>
      </div>

      @if (useRecoveryCode()) {
        <app-text-field
          [field]="mfaForm.recoveryCode"
          label="Código de recuperación"
          autocomplete="off"
          autocapitalize="characters"
          [monospace]="true"
        />
      } @else {
        <app-text-field
          [field]="mfaForm.code"
          label="Código de verificación"
          autocomplete="one-time-code"
          inputMode="numeric"
          [monospace]="true"
        />
      }

      <app-form-errors [form]="mfaForm" />
      <button type="submit" class="btn btn-primary" [disabled]="mfaForm().submitting()">
        {{ mfaForm().submitting() ? 'Verificando…' : 'Verificar' }}
      </button>
      <button type="button" class="btn-link self-center" (click)="toggleMode()">
        {{
          useRecoveryCode() ? 'Usar el código de la aplicación' : 'Usar un código de recuperación'
        }}
      </button>
      <button type="button" class="btn-link self-center" (click)="flow.restart()">
        Volver a iniciar sesión
      </button>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MfaStep {
  protected readonly flow = inject(LoginFlow);
  protected readonly useRecoveryCode = signal(false);

  protected readonly model = signal({ code: '', recoveryCode: '' });
  protected readonly mfaForm = form(this.model, (path) => {
    applyWhen(
      path.code,
      () => !this.useRecoveryCode(),
      (code) => apply(code, totpCodeSchema),
    );
    applyWhen(
      path.recoveryCode,
      () => this.useRecoveryCode(),
      (recoveryCode) => {
        required(recoveryCode, { message: 'Ingrese el código de recuperación.' });
        validate(recoveryCode, ({ value }) =>
          value() !== '' && normalizeRecoveryCode(value()).length !== RECOVERY_CODE_LENGTH
            ? {
                kind: 'recovery-length',
                message: `El código de recuperación debe tener ${RECOVERY_CODE_LENGTH} caracteres.`,
              }
            : undefined,
        );
      },
    );
  });

  protected toggleMode(): void {
    this.useRecoveryCode.update((value) => !value);
    this.model.set({ code: '', recoveryCode: '' });
    this.mfaForm().reset();
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    const useRecovery = this.useRecoveryCode();
    void submit(this.mfaForm, async () => {
      const { code, recoveryCode } = this.model();
      try {
        await this.flow.verifyMfa(
          useRecovery
            ? { recoveryCode: normalizeRecoveryCode(recoveryCode) }
            : { code: normalizeTotp(code) },
        );
        return undefined;
      } catch (error) {
        return problemToFormErrors(error, this.mfaForm, {
          'invalid-credentials': {
            fieldTree: useRecovery ? this.mfaForm.recoveryCode : this.mfaForm.code,
            message: useRecovery
              ? 'El código de recuperación no es válido o ya se usó.'
              : WRONG_CODE_MESSAGE,
          },
        });
      }
    });
  }
}
