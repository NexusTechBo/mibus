import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { Icon } from './icon';

let nextRecoveryCodesId = 0;

@Component({
  selector: 'app-recovery-codes',
  imports: [Icon],
  template: `
    <div class="flex flex-col gap-4">
      <div class="alert-warning">
        Guarde estos códigos en un lugar seguro. Cada uno sirve <strong>una sola vez</strong> para
        entrar si pierde el celular con la aplicación de autenticación. No se volverán a mostrar.
      </div>

      <ol
        class="grid grid-cols-2 gap-2 rounded-button border border-border bg-background p-3 font-mono text-[15px] tracking-wider"
        aria-label="Códigos de recuperación"
      >
        @for (code of codes(); track code) {
          <li class="rounded-pill bg-surface px-2 py-1.5 text-center">{{ code }}</li>
        }
      </ol>

      <div class="flex flex-wrap gap-2">
        <button type="button" class="btn btn-secondary" (click)="copy()">
          <app-icon name="copy" [size]="18" />
          Copiar
        </button>
        <button type="button" class="btn btn-secondary" (click)="download()">
          <app-icon name="download" [size]="18" />
          Descargar
        </button>
        <p class="self-center text-sm text-muted" aria-live="polite">{{ feedback() }}</p>
      </div>

      <label class="flex items-start gap-2 text-sm" [for]="checkboxId">
        <input
          type="checkbox"
          class="mt-0.5 size-5 accent-primary"
          [id]="checkboxId"
          [checked]="saved()"
          (change)="saved.set($any($event.target).checked)"
        />
        Ya guardé mis códigos de recuperación.
      </label>

      <button
        type="button"
        class="btn btn-primary"
        [disabled]="!saved()"
        (click)="acknowledged.emit()"
      >
        {{ continueLabel() }}
      </button>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecoveryCodes {
  readonly codes = input.required<readonly string[]>();
  readonly continueLabel = input('Continuar');
  readonly acknowledged = output();

  protected readonly checkboxId = `codigos-guardados-${nextRecoveryCodesId++}`;
  protected readonly saved = signal(false);
  protected readonly feedback = signal('');

  protected async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.codes().join('\n'));
      this.feedback.set('Códigos copiados.');
    } catch {
      this.feedback.set('No se pudo copiar. Anótelos o descárguelos.');
    }
  }

  protected download(): void {
    const blob = new Blob([`Códigos de recuperación de MiBus\n\n${this.codes().join('\n')}\n`], {
      type: 'text/plain;charset=utf-8',
    });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = 'mibus-codigos-de-recuperacion.txt';
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
    this.feedback.set('Archivo descargado.');
  }
}
