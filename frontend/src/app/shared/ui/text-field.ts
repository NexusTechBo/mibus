import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { FieldTree, FormField } from '@angular/forms/signals';

let nextTextFieldId = 0;

@Component({
  selector: 'app-text-field',
  imports: [FormField],
  template: `
    <div class="flex flex-col gap-1.5">
      <label class="field-label" [for]="inputId">{{ label() }}</label>
      <input
        class="field-input"
        [class.font-mono]="monospace()"
        [class.tracking-widest]="monospace()"
        [id]="inputId"
        [type]="type()"
        [formField]="field()"
        [attr.autocomplete]="autocomplete()"
        [attr.inputmode]="inputMode()"
        [attr.placeholder]="placeholder()"
        [attr.aria-invalid]="showErrors()"
        [attr.aria-describedby]="describedBy()"
        [attr.autocapitalize]="autocapitalize()"
        spellcheck="false"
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
export class TextField {
  readonly field = input.required<FieldTree<string>>();
  readonly label = input.required<string>();
  readonly type = input<'text' | 'email' | 'password' | 'tel' | 'date' | 'time'>('text');
  readonly autocomplete = input<string | null>(null);
  readonly inputMode = input<'text' | 'numeric' | 'email' | 'tel' | null>(null);
  readonly placeholder = input<string | null>(null);
  readonly hint = input<string | null>(null);
  readonly monospace = input(false);
  readonly autocapitalize = input<'off' | 'characters' | null>(null);

  protected readonly inputId = `campo-${nextTextFieldId++}`;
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
