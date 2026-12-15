import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  input,
  OnInit,
  viewChild,
} from '@angular/core';
import { RecoveryCodes } from '../../../shared/ui/recovery-codes';
import { CredentialsStep } from './credentials-step';
import { InitialPasswordStep } from './initial-password-step';
import { LoginFlow } from './login-flow';
import { MfaSetupStep } from './mfa-setup-step';
import { MfaStep } from './mfa-step';

export const SESSION_EXPIRED_MESSAGE = 'Su sesión expiró. Inicie sesión de nuevo.';

@Component({
  selector: 'app-login-page',
  imports: [CredentialsStep, InitialPasswordStep, MfaSetupStep, MfaStep, RecoveryCodes],
  providers: [LoginFlow],
  template: `
    <main class="flex min-h-dvh items-center justify-center bg-background px-4 py-10">
      <div class="flex w-full max-w-md flex-col gap-6">
        <div class="flex flex-col items-center gap-1 text-center">
          <h1 class="font-display text-3xl font-bold tracking-tight">
            MiBus <span class="font-medium text-muted">Panel</span>
          </h1>
          <p class="text-sm text-muted">Administración de la central</p>
        </div>

        <section #card class="card flex flex-col gap-4 p-6 outline-none" tabindex="-1">
          @if (flow.notice(); as notice) {
            <div class="alert-info" role="status">{{ notice }}</div>
          }
          @switch (flow.step().kind) {
            @case ('credentials') {
              <app-credentials-step />
            }
            @case ('initial-password') {
              <app-initial-password-step />
            }
            @case ('mfa-setup') {
              <app-mfa-setup-step />
            }
            @case ('mfa') {
              <app-mfa-step />
            }
            @case ('recovery-codes') {
              <div class="flex flex-col gap-4">
                <div class="flex flex-col gap-1">
                  <h2 class="text-xl font-bold">Códigos de recuperación</h2>
                  <p class="text-sm text-muted">La verificación en dos pasos quedó activada.</p>
                </div>
                <app-recovery-codes
                  [codes]="recoveryCodes()"
                  continueLabel="Entrar al panel"
                  (acknowledged)="flow.acknowledgeRecoveryCodes()"
                />
              </div>
            }
          }
        </section>
      </div>
    </main>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'warnBeforeLeaving($event)' },
})
export class LoginPage implements OnInit {
  protected readonly flow = inject(LoginFlow);
  readonly returnUrl = input<string | undefined>();
  readonly motivo = input<string | undefined>();
  private readonly card = viewChild.required<ElementRef<HTMLElement>>('card');
  private previousStep: string | null = null;

  private readonly injector = inject(Injector);

  protected readonly recoveryCodes = computed(() => {
    const step = this.flow.step();
    return step.kind === 'recovery-codes' ? step.codes : [];
  });

  constructor() {
    effect(() => {
      const kind = this.flow.step().kind;
      if (this.previousStep !== null && this.previousStep !== kind) {
        afterNextRender(() => this.focusStep(), { injector: this.injector });
      }
      this.previousStep = kind;
    });
  }

  protected warnBeforeLeaving(event: BeforeUnloadEvent): void {
    if (this.flow.hasUnsavedRecoveryCodes()) {
      event.preventDefault();
      event.returnValue = '';
    }
  }

  private focusStep(): void {
    const card = this.card().nativeElement;
    const target =
      card.querySelector<HTMLElement>('input:not([tabindex="-1"])') ??
      card.querySelector<HTMLElement>('h2') ??
      card;
    target.focus();
  }

  ngOnInit(): void {
    this.flow.setReturnUrl(this.returnUrl());
    if (this.motivo() === 'expirada') {
      this.flow.setNotice(SESSION_EXPIRED_MESSAGE);
    }
  }
}
