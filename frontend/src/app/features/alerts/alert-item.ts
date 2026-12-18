import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { AlertResponse } from '../../api/models/alert-response';
import { Icon } from '../../shared/ui/icon';
import { acknowledgementText, ALERT_TYPE_ICONS, alertDetail, alertHeadline } from './alert-labels';

@Component({
  selector: 'app-alert-item',
  imports: [Icon],
  template: `
    <div
      class="flex gap-2.5 rounded-control p-2.5"
      [class]="acknowledged() ? 'bg-background' : 'bg-danger-bg'"
    >
      <app-icon
        [name]="icon()"
        [size]="20"
        [class]="acknowledged() ? 'text-muted' : 'text-danger'"
      />
      <div class="flex min-w-0 grow flex-col gap-1">
        <p class="text-[13px]" [class]="acknowledged() ? 'text-label' : 'text-danger'">
          <b class="font-semibold">{{ headline() }}</b>
          @if (showLine()) {
            <span> · línea {{ alert().lineCode }}</span>
          }
          <br />
          {{ detail() }}
        </p>
        @if (acknowledgement(); as text) {
          <p class="text-xs text-muted">
            {{ text }}
            @if (alert().note; as note) {
              <span class="block">«{{ note }}»</span>
            }
          </p>
        }
        <div class="flex flex-wrap items-center gap-2">
          <ng-content />
        </div>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertItem {
  readonly alert = input.required<AlertResponse>();
  readonly now = input.required<number>();
  readonly showLine = input(false);

  protected readonly acknowledged = computed(() => this.alert().acknowledgedAt !== null);
  protected readonly icon = computed(() => ALERT_TYPE_ICONS[this.alert().type]);
  protected readonly headline = computed(() => alertHeadline(this.alert(), this.now()));
  protected readonly detail = computed(() => alertDetail(this.alert(), this.now()));
  protected readonly acknowledgement = computed(() => acknowledgementText(this.alert()));
}
