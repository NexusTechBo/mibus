import { inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { LoginResponse } from '../../../api/models/login-response';
import { MeResponse } from '../../../api/models/me-response';
import { MfaSetupResponse } from '../../../api/models/mfa-setup-response';
import { AuthService } from '../../../api/services/auth.service';
import { safeReturnUrl } from '../../../core/auth/guards';
import { homePathFor } from '../../../core/auth/roles';
import { withoutSessionRefresh } from '../../../core/auth/session-context';
import { SessionStore } from '../../../core/auth/session.store';
import { isProblem } from '../../../shared/forms/problem-details';

export type LoginStep =
  | { kind: 'credentials' }
  | { kind: 'initial-password'; challengeToken: string }
  | { kind: 'mfa-setup'; challengeToken: string; setup: MfaSetupResponse | null }
  | { kind: 'mfa'; challengeToken: string }
  | { kind: 'recovery-codes'; codes: string[]; me: MeResponse };

export const CHALLENGE_EXPIRED_MESSAGE = 'La verificación expiró. Vuelva a iniciar sesión.';
export const UNEXPECTED_STEP_MESSAGE =
  'No se pudo completar el inicio de sesión. Intente de nuevo.';

export interface MfaCode {
  code?: string;
  recoveryCode?: string;
}

@Injectable()
export class LoginFlow {
  private readonly auth = inject(AuthService);
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);

  private readonly currentStep = signal<LoginStep>({ kind: 'credentials' });
  private readonly currentNotice = signal<string | null>(null);
  private readonly currentEmail = signal('');
  private returnUrl: string | null = null;

  readonly step = this.currentStep.asReadonly();
  readonly notice = this.currentNotice.asReadonly();
  readonly email = this.currentEmail.asReadonly();

  hasUnsavedRecoveryCodes(): boolean {
    return this.currentStep().kind === 'recovery-codes' && !this.session.isAuthenticated();
  }

  setReturnUrl(value: unknown): void {
    this.returnUrl = safeReturnUrl(value);
  }

  setNotice(message: string | null): void {
    this.currentNotice.set(message);
  }

  restart(notice: string | null = null): void {
    this.currentNotice.set(notice);
    this.currentStep.set({ kind: 'credentials' });
  }

  async submitCredentials(email: string, password: string): Promise<void> {
    this.currentNotice.set(null);
    this.currentEmail.set(email.trim());
    const response = await firstValueFrom(
      this.auth.login({ body: { email: email.trim(), password } }, withoutSessionRefresh()),
    );
    await this.advance(response);
  }

  async submitInitialPassword(newPassword: string): Promise<void> {
    const challengeToken = this.challengeToken('initial-password');
    await this.guardChallenge(async () => {
      const response = await firstValueFrom(
        this.auth.setInitialPassword(
          { body: { challengeToken, newPassword } },
          withoutSessionRefresh(),
        ),
      );
      await this.advance(response);
    });
  }

  async loadMfaSetup(): Promise<void> {
    const challengeToken = this.challengeToken('mfa-setup');
    await this.guardChallenge(async () => {
      const setup = await firstValueFrom(
        this.auth.setupMfa({ body: { challengeToken } }, withoutSessionRefresh()),
      );
      const step = this.currentStep();
      if (step.kind === 'mfa-setup' && step.challengeToken === challengeToken) {
        this.currentStep.set({ ...step, setup });
      }
    });
  }

  async confirmMfa(code: string): Promise<void> {
    const challengeToken = this.challengeToken('mfa-setup');
    await this.guardChallenge(async () => {
      const response = await firstValueFrom(
        this.auth.confirmMfa({ body: { challengeToken, code } }, withoutSessionRefresh()),
      );
      this.currentStep.set({
        kind: 'recovery-codes',
        codes: response.recoveryCodes,
        me: response.me,
      });
    });
  }

  async verifyMfa(input: MfaCode): Promise<void> {
    const challengeToken = this.challengeToken('mfa');
    await this.guardChallenge(async () => {
      const response = await firstValueFrom(
        this.auth.verifyLoginMfa(
          {
            body: {
              challengeToken,
              code: input.code ?? null,
              recoveryCode: input.recoveryCode ?? null,
            },
          },
          withoutSessionRefresh(),
        ),
      );
      await this.advance(response);
    });
  }

  async acknowledgeRecoveryCodes(): Promise<void> {
    const step = this.currentStep();
    if (step.kind === 'recovery-codes') {
      await this.finish(step.me);
    }
  }

  private async advance(response: LoginResponse): Promise<void> {
    const token = response.challengeToken;
    switch (response.status) {
      case 'Authenticated':
        if (response.me) {
          await this.finish(response.me);
          return;
        }
        break;
      case 'PasswordChangeRequired':
        if (token) {
          this.currentStep.set({ kind: 'initial-password', challengeToken: token });
          return;
        }
        break;
      case 'MfaSetupRequired':
        if (token) {
          this.currentStep.set({ kind: 'mfa-setup', challengeToken: token, setup: null });
          return;
        }
        break;
      case 'MfaRequired':
        if (token) {
          this.currentStep.set({ kind: 'mfa', challengeToken: token });
          return;
        }
        break;
    }
    this.restart(UNEXPECTED_STEP_MESSAGE);
  }

  private async finish(me: MeResponse): Promise<void> {
    this.session.signIn(me);
    await this.router.navigateByUrl(this.returnUrl ?? homePathFor(me.role));
  }

  private challengeToken(kind: 'initial-password' | 'mfa-setup' | 'mfa'): string {
    const step = this.currentStep();
    if (step.kind !== kind) {
      throw new Error(`Paso de inicio de sesión inesperado: ${step.kind}`);
    }
    return step.challengeToken;
  }

  private async guardChallenge(action: () => Promise<void>): Promise<void> {
    try {
      await action();
    } catch (error) {
      if (isProblem(error, 401, 'invalid-challenge')) {
        this.restart(CHALLENGE_EXPIRED_MESSAGE);
        return;
      }
      throw error;
    }
  }
}
