import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { FieldTree } from '@angular/forms/signals';

@Component({
  selector: 'app-form-errors',
  template: `
    <div aria-live="polite">
      @if (messages().length > 0) {
        <div class="alert-danger" role="alert">
          @for (message of messages(); track $index) {
            <p>{{ message }}</p>
          }
        </div>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FormErrors {
  readonly form = input.required<FieldTree<unknown>>();

  protected readonly messages = computed(() =>
    this.form()()
      .errors()
      .map((error) => error.message)
      .filter((message): message is string => !!message),
  );
}
