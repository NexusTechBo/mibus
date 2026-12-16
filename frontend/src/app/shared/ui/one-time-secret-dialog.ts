import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { dialogResult, dialogTitleId, openPanelDialog } from './dialog';
import { Icon } from './icon';

export interface OneTimeSecretData {
  title: string;
  lead: string;
  subject: string;
  leadEnd: string;
  secret: string;
  kind: 'pin' | 'password';
  instructions: string;
  recovery: string;
  note?: string;
  copyLabel: string;
  copiedMessage: string;
  copyFailedMessage?: string;
  doneLabel: string;
}

@Component({
  selector: 'app-one-time-secret-dialog',
  imports: [Icon],
  template: `
    <div class="flex flex-col gap-4 p-5">
      <h2 class="text-lg font-bold" [id]="titleId">{{ data.title }}</h2>
      <p class="text-sm text-label">
        {{ data.lead }} <strong>{{ data.subject }}</strong> {{ data.leadEnd }}
      </p>
      <p
        class="rounded-button border border-border bg-background px-3 py-4 text-center font-mono font-bold break-all select-all"
        [class]="data.kind === 'pin' ? 'text-3xl tracking-[0.4em]' : 'text-2xl tracking-wider'"
        data-testid="secret"
      >
        {{ data.secret }}
      </p>
      <div class="alert-warning">
        {{ data.instructions }} Por seguridad <strong>no se volverá a mostrar</strong>;
        {{ data.recovery }}
        @if (data.note; as note) {
          {{ note }}
        }
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <button type="button" class="btn btn-secondary" (click)="copy()">
          <app-icon name="copy" [size]="18" />
          {{ data.copyLabel }}
        </button>
        <p class="min-w-0 flex-1 basis-60 text-sm text-muted" aria-live="polite">
          {{ feedback() }}
        </p>
      </div>
      <button type="button" class="btn btn-primary" (click)="ref.close()">
        {{ data.doneLabel }}
      </button>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OneTimeSecretDialog {
  protected readonly data = inject<OneTimeSecretData>(DIALOG_DATA);
  protected readonly ref = inject(DialogRef);
  protected readonly titleId = dialogTitleId();
  protected readonly feedback = signal('');

  protected async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.data.secret);
      this.feedback.set(this.data.copiedMessage);
    } catch {
      this.feedback.set(this.data.copyFailedMessage ?? 'No se pudo copiar. Anótelo a mano.');
    }
  }
}

export function showOneTimeSecret(dialog: Dialog, data: OneTimeSecretData): Promise<unknown> {
  return dialogResult(
    openPanelDialog<void, OneTimeSecretData, OneTimeSecretDialog>(
      dialog,
      OneTimeSecretDialog,
      data,
      { disableClose: true, closeOnNavigation: false, width: '28rem' },
    ),
  );
}

export interface TemporaryPasswordData {
  title: string;
  fullName: string;
  email: string;
  password: string;
  note?: string;
}

export function temporaryPasswordSecret(data: TemporaryPasswordData): OneTimeSecretData {
  return {
    title: data.title,
    lead: 'Contraseña temporal de',
    subject: data.fullName,
    leadEnd: `(${data.email}) para su próximo ingreso al panel:`,
    secret: data.password,
    kind: 'password',
    instructions:
      'Anótela o cópiela ahora y entréguesela en persona o por un canal seguro. Al entrar deberá cambiarla y configurar la verificación en dos pasos.',
    recovery: 'si se pierde, restablezca el acceso.',
    note: data.note,
    copyLabel: 'Copiar contraseña',
    copiedMessage:
      'Contraseña copiada. Queda en el portapapeles de este equipo hasta que copie otra cosa: no la pegue en chats ni correos.',
    copyFailedMessage: 'No se pudo copiar. Anótela a mano.',
    doneLabel: 'Listo, ya la anoté',
  };
}

export function showTemporaryPassword(
  dialog: Dialog,
  data: TemporaryPasswordData,
): Promise<unknown> {
  return showOneTimeSecret(dialog, temporaryPasswordSecret(data));
}
