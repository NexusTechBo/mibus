import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { LineSelectionStore } from '../lines/line-selection.store';
import { SessionStore } from '../auth/session.store';

@Component({
  selector: 'app-section-placeholder',
  template: `
    <div class="flex flex-col gap-5">
      <header class="flex flex-col gap-1">
        <h1 class="text-[28px] font-bold tracking-tight">{{ heading() }}</h1>
        @if (session.isTenantStaff() && lines.selectedLine(); as line) {
          <p class="text-sm text-muted">Línea {{ line.code }} · {{ line.name }}</p>
        }
      </header>
      <section class="card flex flex-col gap-2 p-5">
        <h2 class="text-lg font-bold">En construcción</h2>
        <p class="text-sm text-muted">{{ description() }}</p>
      </section>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SectionPlaceholder {
  protected readonly session = inject(SessionStore);
  protected readonly lines = inject(LineSelectionStore);
  readonly heading = input.required<string>();
  readonly description = input.required<string>();
}
