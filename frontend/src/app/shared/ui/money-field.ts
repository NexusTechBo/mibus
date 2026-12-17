import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { FormValueControl, ValidationError } from '@angular/forms/signals';
import { formatBsAmount, parseBs } from '../format/money';

export const INVALID_MONEY_MESSAGE = 'Escriba un monto válido, por ejemplo 3,50.';

let nextMoneyFieldId = 0;

function toCents(text: string): number | null {
  if (text.trim() === '') {
    return null;
  }
  return parseBs(text) ?? Number.NaN;
}

@Component({
  selector: 'app-money-field',
  template: `
    <div class="flex flex-col gap-1">
      <span class="relative">
        <span
          class="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-sm text-muted"
          aria-hidden="true"
          >Bs</span
        >
        <input
          type="text"
          inputmode="decimal"
          autocomplete="off"
          class="field-input pl-9 font-semibold"
          [id]="inputId"
          [value]="text()"
          [disabled]="disabled()"
          [attr.placeholder]="placeholder()"
          [attr.aria-label]="label()"
          [attr.aria-invalid]="!!message()"
          [attr.aria-describedby]="message() ? errorId : null"
          (input)="onInput($any($event.target).value)"
          (blur)="onBlur()"
        />
      </span>
      @if (message(); as text) {
        <p class="field-error" [id]="errorId">{{ text }}</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MoneyField implements FormValueControl<number | null> {
  readonly value = model<number | null>(null);
  readonly label = input.required<string>();
  readonly placeholder = input<string | null>(null);
  readonly error = input<string | null>(null);
  readonly errors = input<readonly ValidationError.WithOptionalFieldTree[]>([]);
  readonly disabled = input(false);
  readonly revealErrors = input(false);
  readonly touch = output<void>();

  protected readonly inputId = `monto-${nextMoneyFieldId++}`;
  protected readonly errorId = `${this.inputId}-error`;

  private readonly typed = signal<{ text: string; value: number | null } | null>(null);
  private readonly left = signal(false);

  protected readonly text = computed(() => {
    const typed = this.typed();
    const value = this.value();
    return typed && Object.is(typed.value, value) ? typed.text : formatBsAmount(value);
  });

  protected readonly message = computed(() => {
    const explicit = this.error() ?? this.errors()[0]?.message ?? null;
    if (explicit) {
      return explicit;
    }
    const value = this.value();
    return value !== null && Number.isNaN(value) && (this.left() || this.revealErrors())
      ? INVALID_MONEY_MESSAGE
      : null;
  });

  protected onInput(text: string): void {
    const value = toCents(text);
    this.typed.set({ text, value });
    this.left.set(false);
    this.value.set(value);
  }

  protected onBlur(): void {
    this.left.set(true);
    const typed = this.typed();
    if (typed && !Number.isNaN(typed.value)) {
      this.typed.set(null);
    }
    this.touch.emit();
  }
}
