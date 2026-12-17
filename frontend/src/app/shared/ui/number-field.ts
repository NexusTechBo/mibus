import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { FieldTree, FormField } from '@angular/forms/signals';

let nextNumberFieldId = 0;

@Component({
  selector: 'app-number-field',
  imports: [FormField],
  template: `
    <div class="flex flex-col gap-1.5">
      <label class="field-label" [for]="inputId">{{ label() }}</label>
      <input
        class="field-input"
        type="number"
        inputmode="numeric"
        [id]="inputId"
        [formField]="field()"
        [attr.aria-invalid]="showErrors()"
        [attr.aria-describedby]="describedBy()"
      />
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
export class NumberField {
  readonly field = input.required<FieldTree<number> | FieldTree<number | null>>();
  readonly label = input.required<string>();
  readonly hint = input<string | null>(null);

  protected readonly inputId = `numero-${nextNumberFieldId++}`;
  protected readonly hintId = `${this.inputId}-ayuda`;
  protected readonly errorId = `${this.inputId}-error`;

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
