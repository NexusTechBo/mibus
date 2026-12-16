import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Icon } from './icon';

@Component({
  selector: 'app-pager',
  imports: [Icon],
  template: `
    @if (total() > 0) {
      <nav
        class="flex flex-wrap items-center justify-between gap-2 text-sm text-muted"
        [attr.aria-label]="label()"
      >
        <p aria-live="polite">{{ first() }}–{{ last() }} de {{ total() }}</p>
        @if (pageCount() > 1) {
          <div class="flex items-center gap-2">
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="page() <= 1"
              (click)="pageChange.emit(page() - 1)"
            >
              <app-icon name="chevronLeft" [size]="16" />
              Anterior
            </button>
            <span>Página {{ page() }} de {{ pageCount() }}</span>
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="page() >= pageCount()"
              (click)="pageChange.emit(page() + 1)"
            >
              Siguiente
              <app-icon name="chevronRight" [size]="16" />
            </button>
          </div>
        }
      </nav>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Pager {
  readonly page = input.required<number>();
  readonly pageSize = input.required<number>();
  readonly total = input.required<number>();
  readonly label = input('Paginación');
  readonly pageChange = output<number>();

  protected readonly pageCount = computed(() =>
    Math.max(1, Math.ceil(this.total() / this.pageSize())),
  );
  protected readonly first = computed(() => (this.page() - 1) * this.pageSize() + 1);
  protected readonly last = computed(() => Math.min(this.page() * this.pageSize(), this.total()));
}
