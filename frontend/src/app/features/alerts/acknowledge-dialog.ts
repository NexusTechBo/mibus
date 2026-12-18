import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, maxLength, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { AlertResponse } from '../../api/models/alert-response';
import { AlertsService } from '../../api/services/alerts.service';
import { formatLaPaz } from '../../shared/format/date-time';
import { problemToFormErrors } from '../../shared/forms/problem-details';
import {
  dialogResult,
  dialogTitleId,
  openPanelDialog,
  whileDialogLocked,
} from '../../shared/ui/dialog';
import { FormErrors } from '../../shared/ui/form-errors';
import { TextareaField } from '../../shared/ui/textarea-field';
import { busLabel } from '../monitoring/labels';
import { ACKNOWLEDGE_NOTE_MAX_LENGTH, ALERT_TYPE_LABELS } from './alert-labels';

export interface AcknowledgeAlertData {
  alert: AlertResponse;
}

@Component({
  selector: 'app-acknowledge-alert-dialog',
  imports: [TextareaField, FormErrors],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">Atender la alerta</h2>
      <dl class="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
        <dt class="text-muted">Alerta</dt>
        <dd class="font-semibold">{{ typeLabel }}</dd>
        <dt class="text-muted">Bus</dt>
        <dd>{{ bus }} · línea {{ data.alert.lineCode }}</dd>
        <dt class="text-muted">Chofer</dt>
        <dd>{{ data.alert.driver.fullName }}</dd>
        <dt class="text-muted">Desde</dt>
        <dd>{{ startedAt }}</dd>
      </dl>
      <p class="text-sm text-label">
        Queda registrado quién la atendió y cuándo. Atenderla no la cierra: se cierra sola cuando el
        bus vuelve a la normalidad o termina el turno.
      </p>
      <app-textarea-field
        [field]="acknowledgeForm.note"
        label="Nota (opcional)"
        hint="Por ejemplo: se llamó al chofer, desvío por un bloqueo."
      />
      <app-form-errors [form]="acknowledgeForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="acknowledgeForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="acknowledgeForm().submitting()">
          {{ acknowledgeForm().submitting() ? 'Guardando…' : 'Marcar como atendida' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AcknowledgeAlertDialog {
  protected readonly data = inject<AcknowledgeAlertData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<AlertResponse>>(DialogRef);
  private readonly alerts = inject(AlertsService);
  protected readonly titleId = dialogTitleId();
  protected readonly typeLabel = ALERT_TYPE_LABELS[this.data.alert.type];
  protected readonly bus = `${busLabel(this.data.alert.internalNumber)} (${this.data.alert.plate})`;
  protected readonly startedAt = formatLaPaz(this.data.alert.startedAt);

  protected readonly model = signal({ note: '' });
  protected readonly acknowledgeForm = form(this.model, (path) => {
    maxLength(path.note, ACKNOWLEDGE_NOTE_MAX_LENGTH, {
      message: `La nota no puede tener más de ${ACKNOWLEDGE_NOTE_MAX_LENGTH} caracteres.`,
    });
  });

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.acknowledgeForm, () =>
      whileDialogLocked(this.ref, async () => {
        const note = this.model().note.trim();
        try {
          const alert = await firstValueFrom(
            this.alerts.acknowledgeAlert({ id: this.data.alert.id, body: { note: note || null } }),
          );
          this.ref.close(alert);
          return undefined;
        } catch (error) {
          return problemToFormErrors(error, this.acknowledgeForm);
        }
      }),
    );
  }
}

export function openAcknowledgeAlert(
  dialog: Dialog,
  alert: AlertResponse,
): Promise<AlertResponse | undefined> {
  return dialogResult(
    openPanelDialog<AlertResponse, AcknowledgeAlertData, AcknowledgeAlertDialog>(
      dialog,
      AcknowledgeAlertDialog,
      { alert },
      { restoreFocus: false },
    ),
  );
}
