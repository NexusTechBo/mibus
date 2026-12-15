import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  OnInit,
  signal,
} from '@angular/core';
import { apply, form, submit } from '@angular/forms/signals';
import { problemMessage, problemToFormErrors } from '../../../shared/forms/problem-details';
import {
  normalizeTotp,
  totpCodeSchema,
  WRONG_CODE_MESSAGE,
} from '../../../shared/forms/totp-rules';
import { FormErrors } from '../../../shared/ui/form-errors';
import { QrCode } from '../../../shared/ui/qr-code';
import { TextField } from '../../../shared/ui/text-field';
import { LoginFlow } from './login-flow';

@Component({
  selector: 'app-mfa-setup-step',
  imports: [TextField, FormErrors, QrCode],
  template: `
    <div class="flex flex-col gap-4">
      <div class="flex flex-col gap-1">
        <h2 class="text-xl font-bold">Active la verificación en dos pasos</h2>
        <p class="text-sm text-muted">
          Es obligatoria para entrar al panel. Use una aplicación de autenticación en su celular
          (Google Authenticator, Microsoft Authenticator u otra compatible).
        </p>
      </div>

      @if (setup(); as mfa) {
        <p class="text-sm">
          Abra la aplicación y agregue una cuenta nueva escaneando este código QR.
        </p>
        @defer (on immediate) {
          <app-qr-code
            class="mx-auto size-48 rounded-button border border-border p-2"
            [text]="mfa.otpauthUri"
            label="Código QR para configurar la verificación en dos pasos"
          />
        } @placeholder {
          <div class="mx-auto size-48 rounded-button border border-border"></div>
        }
        <div class="flex flex-col gap-1 text-sm">
          <p class="text-muted">¿No puede escanearlo? Ingrese esta clave en la aplicación:</p>
          <p
            class="rounded-pill bg-background px-3 py-2 text-center font-mono text-[15px] tracking-wider break-all"
          >
            {{ groupedSecret() }}
          </p>
        </div>

        <form class="flex flex-col gap-4" novalidate (submit)="onSubmit($event)">
          <app-text-field
            [field]="codeForm.code"
            label="Código de 6 dígitos que muestra la aplicación"
            autocomplete="one-time-code"
            inputMode="numeric"
            [monospace]="true"
          />
          <app-form-errors [form]="codeForm" />
          <button type="submit" class="btn btn-primary" [disabled]="codeForm().submitting()">
            {{ codeForm().submitting() ? 'Verificando…' : 'Activar y continuar' }}
          </button>
        </form>
      } @else if (loadError(); as message) {
        <div class="alert-danger" role="alert">{{ message }}</div>
        <button type="button" class="btn btn-secondary" (click)="load()">Reintentar</button>
      } @else {
        <p class="text-sm text-muted" role="status">Preparando la configuración…</p>
      }

      <button type="button" class="btn-link self-center" (click)="flow.restart()">
        Volver a iniciar sesión
      </button>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MfaSetupStep implements OnInit {
  protected readonly flow = inject(LoginFlow);
  protected readonly loadError = signal<string | null>(null);

  protected readonly setup = computed(() => {
    const step = this.flow.step();
    return step.kind === 'mfa-setup' ? step.setup : null;
  });

  protected readonly groupedSecret = computed(
    () =>
      this.setup()
        ?.secret.match(/.{1,4}/g)
        ?.join(' ') ?? '',
  );

  protected readonly model = signal({ code: '' });
  protected readonly codeForm = form(this.model, (path) => {
    apply(path.code, totpCodeSchema);
  });

  ngOnInit(): void {
    if (!this.setup()) {
      void this.load();
    }
  }

  protected async load(): Promise<void> {
    this.loadError.set(null);
    try {
      await this.flow.loadMfaSetup();
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.codeForm, async () => {
      try {
        await this.flow.confirmMfa(normalizeTotp(this.model().code));
        return undefined;
      } catch (error) {
        return problemToFormErrors(error, this.codeForm, {
          'invalid-credentials': { fieldTree: this.codeForm.code, message: WRONG_CODE_MESSAGE },
        });
      }
    });
  }
}
