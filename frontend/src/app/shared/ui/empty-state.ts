import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Icon, IconName } from './icon';

@Component({
  selector: 'app-empty-state',
  imports: [Icon],
  template: `
    <div class="flex flex-col items-center gap-3 px-4 py-10 text-center">
      <span
        class="flex size-12 items-center justify-center rounded-full bg-primary-soft text-primary"
        aria-hidden="true"
      >
        <app-icon [name]="icon()" [size]="24" />
      </span>
      <h2 class="text-lg font-bold">{{ heading() }}</h2>
      @if (description(); as text) {
        <p class="max-w-md text-sm text-muted">{{ text }}</p>
      }
      <ng-content />
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmptyState {
  readonly heading = input.required<string>();
  readonly description = input<string | null>(null);
  readonly icon = input<IconName>('search');
}
