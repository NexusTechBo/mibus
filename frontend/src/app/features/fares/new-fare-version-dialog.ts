import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { form, FormField, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { FareTableResponse } from '../../api/models/fare-table-response';
import { FareTableSummaryResponse } from '../../api/models/fare-table-summary-response';
import { FaresService } from '../../api/services/fares.service';
import { isProblem, problemMessage, SERVER_ERROR_KIND } from '../../shared/forms/problem-details';
import { dialogTitleId, whileDialogLocked } from '../../shared/ui/dialog';
import { FormErrors } from '../../shared/ui/form-errors';
import { FARE_STATE_LABELS, validityLabel } from './fare-labels';

export interface NewFareVersionData {
  lineId: string;
  lineCode: string;
  versions: readonly FareTableSummaryResponse[];
}

export type NewFareVersionResult =
  { kind: 'created'; table: FareTableResponse } | { kind: 'draft-exists' };

export function defaultCopySource(versions: readonly FareTableSummaryResponse[]): string {
  return (
    versions.find((version) => version.state === 'Scheduled')?.id ??
    versions.find((version) => version.state === 'Current')?.id ??
    ''
  );
}

@Component({
  selector: 'app-new-fare-version-dialog',
  imports: [FormField, FormErrors],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">Nueva versión · Línea {{ data.lineCode }}</h2>
      <p class="text-sm text-muted">
        Se crea un borrador. La tarifa vigente no cambia hasta que publique el borrador.
      </p>
      <fieldset class="flex flex-col gap-1">
        <legend class="field-label">Copiar de</legend>
        @for (option of options; track option.id) {
          <label class="flex min-h-11 items-start gap-2 py-1 text-sm">
            <input
              type="radio"
              class="mt-1"
              [value]="option.id"
              [formField]="versionForm.copyFromId"
            />
            <span class="flex flex-col">
              <span class="font-semibold"
                >Versión {{ option.version }} · {{ stateLabels[option.state] }}</span
              >
              <span class="text-muted">{{ validity(option) }}</span>
            </span>
          </label>
        }
        <label class="flex min-h-11 items-center gap-2 text-sm">
          <input type="radio" value="" [formField]="versionForm.copyFromId" />
          <span class="font-semibold">Empezar vacía</span>
        </label>
      </fieldset>
      <app-form-errors [form]="versionForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="versionForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="versionForm().submitting()">
          {{ versionForm().submitting() ? 'Creando…' : 'Crear borrador' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NewFareVersionDialog {
  protected readonly data = inject<NewFareVersionData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<NewFareVersionResult>>(DialogRef);
  private readonly fares = inject(FaresService);
  protected readonly titleId = dialogTitleId();
  protected readonly stateLabels = FARE_STATE_LABELS;

  protected readonly options = this.data.versions
    .filter((version) => version.state !== 'Draft')
    .sort((a, b) => b.version - a.version);

  protected readonly model = signal({ copyFromId: defaultCopySource(this.data.versions) });
  protected readonly versionForm = form(this.model);

  protected validity(version: FareTableSummaryResponse): string {
    return validityLabel(version.effectiveFrom, version.effectiveUntil);
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.versionForm, () =>
      whileDialogLocked(this.ref, async () => {
        const copyFromId = this.model().copyFromId;
        try {
          const table = await firstValueFrom(
            this.fares.createFareTable({
              body: copyFromId
                ? { lineId: this.data.lineId, copyFromId }
                : { lineId: this.data.lineId },
            }),
          );
          this.ref.close({ kind: 'created', table });
          return undefined;
        } catch (error) {
          if (isProblem(error, 409, 'conflict')) {
            this.ref.close({ kind: 'draft-exists' });
            return undefined;
          }
          return [{ kind: SERVER_ERROR_KIND, message: problemMessage(error) }];
        }
      }),
    );
  }
}
