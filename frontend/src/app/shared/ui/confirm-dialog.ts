import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { isConcurrencyConflict, problemMessage } from '../forms/problem-details';
import { dialogResult, dialogTitleId, openPanelDialog, whileDialogLocked } from './dialog';

export interface ConfirmDialogData {
  title: string;
  message: string;
  confirmLabel: string;
  busyLabel?: string;
  tone?: 'primary' | 'danger';
  action: () => Promise<unknown>;
  reload?: () => void;
}

@Component({
  selector: 'app-confirm-dialog',
  template: `
    <div class="flex flex-col gap-4 p-5">
      <h2 class="text-lg font-bold" [id]="titleId">{{ data.title }}</h2>
      <p class="text-sm text-label">{{ data.message }}</p>
      <div aria-live="polite">
        @if (error(); as message) {
          <div class="alert-danger flex flex-col items-start gap-2" role="alert">
            <p>{{ message }}</p>
            @if (stale() && data.reload) {
              <button type="button" class="btn btn-secondary btn-sm" (click)="reload()">
                Volver a cargar
              </button>
            }
          </div>
        }
      </div>
      <div class="flex flex-wrap justify-end gap-2">
        <button type="button" class="btn btn-secondary" [disabled]="busy()" (click)="cancel()">
          Cancelar
        </button>
        <button
          type="button"
          class="btn"
          [class.btn-primary]="data.tone !== 'danger'"
          [class.btn-danger]="data.tone === 'danger'"
          [disabled]="busy()"
          (click)="confirm()"
        >
          {{ busy() ? (data.busyLabel ?? 'Procesando…') : data.confirmLabel }}
        </button>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmDialog {
  protected readonly data = inject<ConfirmDialogData>(DIALOG_DATA);
  private readonly ref = inject<DialogRef<boolean>>(DialogRef);
  protected readonly titleId = dialogTitleId();
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly stale = signal(false);

  protected cancel(): void {
    this.ref.close(false);
  }

  protected reload(): void {
    this.data.reload?.();
    this.ref.close(false);
  }

  protected async confirm(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.stale.set(false);
    try {
      await whileDialogLocked(this.ref, () => this.data.action());
      this.ref.close(true);
    } catch (error) {
      this.error.set(problemMessage(error));
      this.stale.set(isConcurrencyConflict(error));
    } finally {
      this.busy.set(false);
    }
  }
}

export function confirmAction(dialog: Dialog, data: ConfirmDialogData): Promise<boolean> {
  return dialogResult(
    openPanelDialog<boolean, ConfirmDialogData, ConfirmDialog>(dialog, ConfirmDialog, data),
  ).then((result) => result === true);
}
