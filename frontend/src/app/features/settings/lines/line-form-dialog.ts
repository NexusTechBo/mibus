import { Dialog, DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { form, maxLength, pattern, required, submit } from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { LineResponse } from '../../../api/models/line-response';
import { LinesService } from '../../../api/services/lines.service';
import { EditConflict } from '../../../shared/forms/concurrency';
import { problemToFormErrors } from '../../../shared/forms/problem-details';
import { ConflictNotice } from '../../../shared/ui/conflict-notice';
import {
  dialogResult,
  dialogTitleId,
  openPanelDialog,
  whileDialogLocked,
} from '../../../shared/ui/dialog';
import { FormErrors } from '../../../shared/ui/form-errors';
import { TextField } from '../../../shared/ui/text-field';

export const DEFAULT_LINE_COLOR = '#0E6B55';
const CODE_MAX_LENGTH = 10;
const NAME_MAX_LENGTH = 120;
const HEX_COLOR = /^\s*#?[0-9A-Fa-f]{6}\s*$/;

export function normalizeColor(value: string): string {
  const trimmed = value.trim().toUpperCase();
  return trimmed.startsWith('#') ? trimmed : `#${trimmed}`;
}

function lineModel(line: LineResponse | null) {
  return {
    code: line?.code ?? '',
    name: line?.name ?? '',
    color: line?.color ?? DEFAULT_LINE_COLOR,
  };
}

export interface LineFormData {
  line: LineResponse | null;
}

@Component({
  selector: 'app-line-form-dialog',
  imports: [TextField, FormErrors, ConflictNotice],
  template: `
    <form class="flex flex-col gap-4 p-5" novalidate (submit)="onSubmit($event)">
      <h2 class="text-lg font-bold" [id]="titleId">
        {{ data.line ? 'Editar línea' : 'Registrar línea' }}
      </h2>
      <div class="grid gap-4 sm:grid-cols-[8rem_1fr]">
        <app-text-field
          [field]="lineForm.code"
          label="Código"
          autocomplete="off"
          autocapitalize="characters"
          hint="Ej.: 105"
        />
        <app-text-field [field]="lineForm.name" label="Nombre" autocomplete="off" />
      </div>
      <div class="flex items-end gap-3">
        <label class="flex flex-col gap-1.5">
          <span class="field-label">Muestra</span>
          <input
            type="color"
            class="h-11 w-14 cursor-pointer rounded-control border border-border-input bg-surface p-1"
            aria-label="Elegir el color de la línea"
            [value]="pickerColor()"
            (input)="pickColor($any($event.target).value)"
          />
        </label>
        <div class="grow">
          <app-text-field
            [field]="lineForm.color"
            label="Color (hexadecimal)"
            autocomplete="off"
            [monospace]="true"
            hint="Formato #RRGGBB. Se usa en el mapa y en la app del pasajero."
          />
        </div>
      </div>
      <app-conflict-notice
        [message]="conflict.message()"
        [notice]="conflict.notice()"
        [reloading]="conflict.reloading()"
        (reload)="conflict.reload()"
      />
      <app-form-errors [form]="lineForm" />
      <div class="flex flex-wrap justify-end gap-2">
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="lineForm().submitting()"
          (click)="ref.close()"
        >
          Cancelar
        </button>
        <button type="submit" class="btn btn-primary" [disabled]="lineForm().submitting()">
          {{ lineForm().submitting() ? 'Guardando…' : 'Guardar línea' }}
        </button>
      </div>
    </form>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineFormDialog {
  protected readonly data = inject<LineFormData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<LineResponse>>(DialogRef);
  private readonly lines = inject(LinesService);
  protected readonly titleId = dialogTitleId();

  protected readonly model = signal(lineModel(this.data.line));
  protected readonly conflict = new EditConflict<LineResponse, ReturnType<typeof lineModel>>(
    this.data.line,
    this.model,
    lineModel,
    (id) => firstValueFrom(this.lines.getLine({ id })),
  );

  protected readonly lineForm = form(this.model, (path) => {
    required(path.code, { message: 'Ingrese el código de la línea.' });
    maxLength(path.code, CODE_MAX_LENGTH, {
      message: `El código no puede tener más de ${CODE_MAX_LENGTH} caracteres.`,
    });
    required(path.name, { message: 'Ingrese el nombre de la línea.' });
    maxLength(path.name, NAME_MAX_LENGTH, {
      message: `El nombre no puede tener más de ${NAME_MAX_LENGTH} caracteres.`,
    });
    required(path.color, { message: 'Ingrese el color de la línea.' });
    pattern(path.color, HEX_COLOR, { message: 'El color debe tener el formato #RRGGBB.' });
  });

  protected readonly pickerColor = computed(() => {
    const color = this.model().color;
    return HEX_COLOR.test(color) ? normalizeColor(color).toLowerCase() : '#000000';
  });

  protected pickColor(value: string): void {
    this.model.update((current) => ({ ...current, color: normalizeColor(value) }));
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    void submit(this.lineForm, () =>
      whileDialogLocked(this.ref, async () => {
        this.conflict.clear();
        const value = this.model();
        const body = {
          code: value.code.trim(),
          name: value.name.trim(),
          color: normalizeColor(value.color),
        };
        try {
          const current = this.conflict.record();
          const saved = await firstValueFrom(
            current
              ? this.lines.updateLine({
                  id: current.id,
                  body: { ...body, active: current.active, version: current.version },
                })
              : this.lines.createLine({ body }),
          );
          this.ref.close(saved);
          return undefined;
        } catch (error) {
          if (this.conflict.capture(error)) {
            return undefined;
          }
          return problemToFormErrors(error, this.lineForm);
        }
      }),
    );
  }
}

export function openLineForm(
  dialog: Dialog,
  line: LineResponse | null,
): Promise<LineResponse | undefined> {
  return dialogResult(
    openPanelDialog<LineResponse, LineFormData, LineFormDialog>(dialog, LineFormDialog, { line }),
  );
}
