import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { apply, form, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../../api/services/auth.service';
import { problemToFormErrors } from '../../shared/forms/problem-details';
import { normalizeTotp, totpCodeSchema, WRONG_CODE_MESSAGE } from '../../shared/forms/totp-rules';
import { FormErrors } from '../../shared/ui/form-errors';
import { RecoveryCodes } from '../../shared/ui/recovery-codes';
import { TextField } from '../../shared/ui/text-field';

@Component({
  selector: 'app-recovery-codes-panel',
  imports: [TextField, FormErrors, RecoveryCodes],
  template: `
    @if (codes(); as newCodes) {
      <div class="max-w-md">
        <app-recovery-codes
          [codes]="newCodes"
          continueLabel="Listo"
          (acknowledged)="codes.set(null)"
        />
      </div>
    } @else {
      <form class="flex max-w-md flex-col gap-4" novalidate (submit)="onSubmit($event)">
        <p class="text-sm text-muted">
          Genere 10 códigos nuevos si perdió los anteriores o ya usó varios. Los códigos anteriores
          dejarán de funcionar.
        </p>
        <app-text-field
          [field]="codeForm.code"
          label="Código de su aplicación de autenticación"
          autocomplete="one-time-code"
          inputMode="numeric"
          [monospace]="true"
        />
        <app-form-errors [form]="codeForm" />
        <button
          type="submit"
          class="btn btn-primary self-start"
          [disabled]="codeForm().submitting()"
        >
          {{ codeForm().submitting() ? 'Generando…' : 'Generar códigos nuevos' }}
        </button>
      </form>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecoveryCodesPanel {
  private readonly auth = inject(AuthService);
  protected readonly codes = signal<string[] | null>(null);

  protected readonly model = signal({ code: '' });
  protected readonly codeForm = form(this.model, (path) => {
    apply(path.code, totpCodeSchema);
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.codeForm, async () => {
      try {
        const response = await firstValueFrom(
          this.auth.regenerateRecoveryCodes({ body: { code: normalizeTotp(this.model().code) } }),
        );
        this.model.set({ code: '' });
        this.codeForm().reset();
        this.codes.set(response.recoveryCodes);
        return undefined;
      } catch (error) {
        return problemToFormErrors(error, this.codeForm, {
          'invalid-credentials': { fieldTree: this.codeForm.code, message: WRONG_CODE_MESSAGE },
        });
      }
    });
  }
}
