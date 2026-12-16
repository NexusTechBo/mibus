import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, maxLength, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { ShiftDetailResponse } from '../../api/models/shift-detail-response';
import { ShiftsService } from '../../api/services/shifts.service';
import { problemToFormErrors } from '../../shared/forms/problem-details';
import {
  dialogResult,
  dialogTitleId,
  openPanelDialog,
  whileDialogLocked,
} from '../../shared/ui/dialog';
import { FormErrors } from '../../shared/ui/form-errors';
import { TextareaField } from '../../shared/ui/textarea-field';

export interface ForceCloseData {
  shiftId: string;
  busLabel: string;
  driverName: string;
}

export const CLOSE_NOTE_MAX_LENGTH = 500;

@Component({
  selector: 'app-force-close-dialog',
  imports: [TextareaField, FormErrors],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">¿Cerrar a la fuerza el turno?</h2>
      <p class="text-sm text-label">
        Se cerrará el turno de <strong>{{ data.driverName }}</strong> en el {{ data.busLabel }} y la
        vuelta en curso. El bus dejará de aparecer en el mapa y la app del chofer mostrará que el
        turno terminó. Queda registrado en la auditoría.
      </p>
      <app-textarea-field
        [field]="closeForm.note"
        label="Nota (opcional)"
        hint="Por ejemplo: el chofer olvidó terminar el turno."
      />
      <app-form-errors [form]="closeForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="closeForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-danger" [disabled]="closeForm().submitting()">
          {{ closeForm().submitting() ? 'Cerrando…' : 'Cerrar turno' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ForceCloseDialog {
  protected readonly data = inject<ForceCloseData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<ShiftDetailResponse>>(DialogRef);
  private readonly shifts = inject(ShiftsService);
  protected readonly titleId = dialogTitleId();

  protected readonly model = signal({ note: '' });
  protected readonly closeForm = form(this.model, (path) => {
    maxLength(path.note, CLOSE_NOTE_MAX_LENGTH, {
      message: `La nota no puede tener más de ${CLOSE_NOTE_MAX_LENGTH} caracteres.`,
    });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.closeForm, () =>
      whileDialogLocked(this.ref, async () => {
        const note = this.model().note.trim();
        try {
          const shift = await firstValueFrom(
            this.shifts.forceCloseShift({ id: this.data.shiftId, body: { note: note || null } }),
          );
          this.ref.close(shift);
          return undefined;
        } catch (error) {
          return problemToFormErrors(error, this.closeForm);
        }
      }),
    );
  }
}

export function openForceClose(
  dialog: Dialog,
  data: ForceCloseData,
): Promise<ShiftDetailResponse | undefined> {
  return dialogResult(
    openPanelDialog<ShiftDetailResponse, ForceCloseData, ForceCloseDialog>(
      dialog,
      ForceCloseDialog,
      data,
    ),
  );
}
