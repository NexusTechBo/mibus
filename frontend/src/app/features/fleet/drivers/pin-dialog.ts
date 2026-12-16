import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { dialogTitleId } from '../../../shared/ui/dialog';
import { Icon } from '../../../shared/ui/icon';

export interface PinDialogData {
  driverName: string;
  pin: string;
  reason: 'created' | 'reset';
}

@Component({
  selector: 'app-pin-dialog',
  imports: [Icon],
  template: `
    <div class="flex flex-col gap-4 p-5">
      <h2 class="text-lg font-bold" [id]="titleId">
        {{ data.reason === 'created' ? 'Chofer registrado' : 'PIN restablecido' }}
      </h2>
      <p class="text-sm text-label">
        PIN de <strong>{{ data.driverName }}</strong> para entrar a la app del chofer con su CI:
      </p>
      <p
        class="rounded-button border border-border bg-background py-4 text-center font-mono text-3xl font-bold tracking-[0.4em]"
        data-testid="pin"
      >
        {{ data.pin }}
      </p>
      <div class="alert-warning">
        Anótelo o cópielo ahora y entrégueselo al chofer en persona. Por seguridad
        <strong>no se volverá a mostrar</strong>; si se pierde, restablézcalo.
        @if (data.reason === 'reset') {
          Las sesiones abiertas del chofer se cerraron.
        }
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <button type="button" class="btn btn-secondary" (click)="copy()">
          <app-icon name="copy" [size]="18" />
          Copiar PIN
        </button>
        <p class="min-w-0 flex-1 basis-60 text-sm text-muted" aria-live="polite">
          {{ feedback() }}
        </p>
      </div>
      <button type="button" class="btn btn-primary" (click)="ref.close()">
        Listo, ya lo anoté
      </button>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PinDialog {
  protected readonly data = inject<PinDialogData>(DIALOG_DATA);
  protected readonly ref = inject(DialogRef);
  protected readonly titleId = dialogTitleId();
  protected readonly feedback = signal('');

  protected async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.data.pin);
      this.feedback.set(
        'PIN copiado. Queda en el portapapeles de este equipo hasta que copie otra cosa: no lo pegue en chats ni correos.',
      );
    } catch {
      this.feedback.set('No se pudo copiar. Anótelo a mano.');
    }
  }
}
