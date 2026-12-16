import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

@Component({
  selector: 'app-conflict-notice',
  template: `
    <div aria-live="polite">
      @if (message(); as text) {
        <div class="alert-warning flex flex-col items-start gap-2" role="alert">
          <p>{{ text }}</p>
          <button
            type="button"
            class="btn btn-secondary btn-sm"
            [disabled]="reloading()"
            (click)="reload.emit()"
          >
            {{ reloading() ? 'Cargando…' : 'Volver a cargar' }}
          </button>
        </div>
      } @else if (notice(); as text) {
        <p class="alert-info" role="status">{{ text }}</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConflictNotice {
  readonly message = input<string | null>(null);
  readonly notice = input<string | null>(null);
  readonly reloading = input(false);
  readonly reload = output<void>();
}
