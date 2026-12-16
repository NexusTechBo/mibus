import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { FieldTree, FormField } from '@angular/forms/signals';

export interface SelectOption {
  value: string;
  label: string;
  disabled?: boolean;
}

let nextSelectFieldId = 0;

@Component({
  selector: 'app-select-field',
  imports: [FormField],
  template: `
    <div class="flex flex-col gap-1.5">
      <label class="field-label" [for]="selectId">{{ label() }}</label>
      <select
        class="field-input"
        [id]="selectId"
        [formField]="field()"
        [attr.aria-invalid]="showErrors()"
        [attr.aria-describedby]="describedBy()"
      >
        @if (placeholder(); as text) {
          <option value="">{{ text }}</option>
        }
        @for (option of options(); track option.value) {
          <option [value]="option.value" [disabled]="option.disabled ?? false">
            {{ option.label }}
          </option>
        }
      </select>
      @if (hint(); as hintText) {
        <p class="text-[13px] text-muted" [id]="hintId">{{ hintText }}</p>
      }
      @if (showErrors()) {
        <p class="field-error" [id]="errorId">{{ errorMessage() }}</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectField {
  readonly field = input.required<FieldTree<string>>();
  readonly label = input.required<string>();
  readonly options = input.required<readonly SelectOption[]>();
  readonly placeholder = input<string | null>(null);
  readonly hint = input<string | null>(null);

  protected readonly selectId = `seleccion-${nextSelectFieldId++}`;
  protected readonly hintId = `${this.selectId}-ayuda`;
  protected readonly errorId = `${this.selectId}-error`;

  protected readonly showErrors = computed(() => {
    const state = this.field()();
    return state.touched() && state.errors().length > 0;
  });

  protected readonly errorMessage = computed(() => this.field()().errors()[0]?.message ?? '');

  protected readonly describedBy = computed(() => {
    const ids = [this.hint() ? this.hintId : null, this.showErrors() ? this.errorId : null].filter(
      (id): id is string => id !== null,
    );
    return ids.length > 0 ? ids.join(' ') : null;
  });
}
