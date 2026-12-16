import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { FieldTree, FormField } from '@angular/forms/signals';

let nextTextareaFieldId = 0;

@Component({
  selector: 'app-textarea-field',
  imports: [FormField],
  template: `
    <div class="flex flex-col gap-1.5">
      <label class="field-label" [for]="inputId">{{ label() }}</label>
      <textarea
        class="field-input h-auto min-h-24 py-2.5"
        [id]="inputId"
        [rows]="rows()"
        [formField]="field()"
        [attr.aria-invalid]="showErrors()"
        [attr.aria-describedby]="describedBy()"
      ></textarea>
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
export class TextareaField {
  readonly field = input.required<FieldTree<string>>();
  readonly label = input.required<string>();
  readonly hint = input<string | null>(null);
  readonly rows = input(3);

  protected readonly inputId = `texto-${nextTextareaFieldId++}`;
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
