import { Dialog } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  Injector,
  linkedSignal,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { AlertResponse } from '../../api/models/alert-response';
import { AlertSummaryStore } from '../../core/alerts/alert-summary.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { EmptyState } from '../../shared/ui/empty-state';
import { focusFirstAfterRender } from '../../shared/ui/focus';
import { busLabel } from '../monitoring/labels';
import { openAcknowledgeAlert } from './acknowledge-dialog';
import { AlertItem } from './alert-item';
import { OpenAlertsFeed } from './open-alerts-feed';

@Component({
  selector: 'app-active-alerts',
  imports: [RouterLink, EmptyState, AlertItem],
  providers: [OpenAlertsFeed],
  template: `
    <div class="flex flex-col gap-4">
      <div class="flex flex-wrap items-end justify-between gap-3">
        <div class="flex flex-col gap-1">
          <p class="text-sm text-muted" aria-live="polite">{{ summaryText() }}</p>
          <p class="text-xs text-muted">
            Se actualiza cada 15 segundos. Atender una alerta no la cierra: se cierra sola cuando el
            bus vuelve a la normalidad o termina el turno.
          </p>
        </div>
        <div class="flex flex-wrap items-end gap-3">
          <label class="flex flex-col gap-1.5">
            <span class="field-label">Línea</span>
            <select class="field-input" (change)="lineFilter.set($any($event.target).value)">
              <option value="" [selected]="lineFilter() === ''">Todas las líneas</option>
              @for (line of lines.lines(); track line.id) {
                <option [value]="line.id" [selected]="line.id === lineFilter()">
                  {{ line.code }} · {{ line.name }}
                </option>
              }
            </select>
          </label>
          <label class="flex min-h-11 items-center gap-2 text-sm">
            <input
              type="checkbox"
              class="size-5 accent-primary"
              [checked]="onlyPending()"
              (change)="onlyPending.set($any($event.target).checked)"
            />
            Solo sin atender
          </label>
        </div>
      </div>

      <div aria-live="polite">
        @if (notice(); as message) {
          <p id="aviso-alertas" class="alert-info" role="status" tabindex="-1">{{ message }}</p>
        }
      </div>

      @if (feed.status() === 'error') {
        <p class="alert-warning" role="status">
          No se pudieron actualizar las alertas. Se reintentará en unos segundos.
        </p>
      }

      <section
        id="lista-alertas"
        class="card flex flex-col gap-2 p-4"
        aria-label="Alertas activas"
        tabindex="-1"
      >
        @if (feed.status() === 'loading') {
          <p class="text-sm text-muted" role="status">Cargando alertas…</p>
        } @else if (visible().length === 0 && feed.status() === 'ready') {
          <app-empty-state
            icon="check"
            [heading]="
              onlyPending() && feed.alerts().length > 0
                ? 'Todas las alertas están atendidas'
                : 'Sin alertas activas'
            "
            description="Cuando un bus salga de su ruta, se detenga en mitad del recorrido o deje de enviar señal, aparecerá aquí."
          />
        } @else {
          <ul class="flex flex-col gap-2">
            @for (alert of visible(); track alert.id) {
              <li>
                <app-alert-item [alert]="alert" [now]="now()" [showLine]="true">
                  @if (!alert.acknowledgedAt) {
                    <button
                      type="button"
                      class="btn btn-primary btn-sm"
                      [id]="'alerta-' + alert.id + '-atender'"
                      [attr.aria-label]="'Atender la alerta del ' + label(alert)"
                      (click)="acknowledge(alert)"
                    >
                      Atender
                    </button>
                  }
                  <a
                    class="btn btn-secondary btn-sm"
                    routerLink="/monitoreo"
                    [id]="'alerta-' + alert.id + '-mapa'"
                    [queryParams]="{ linea: alert.lineId, bus: alert.busId }"
                    [attr.aria-label]="'Ver en el mapa el ' + label(alert)"
                    >Ver en el mapa</a
                  >
                  <a
                    class="btn-link text-sm"
                    [routerLink]="['/turnos', alert.shiftId]"
                    [attr.aria-label]="'Ver el turno del ' + label(alert)"
                    >Ver el turno</a
                  >
                </app-alert-item>
              </li>
            }
          </ul>
          @if (feed.total() > feed.alerts().length) {
            <p class="text-xs text-muted">
              Se muestran las {{ feed.alerts().length }} más recientes de {{ feed.total() }}.
            </p>
          }
        }
      </section>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ActiveAlerts {
  protected readonly feed = inject(OpenAlertsFeed);
  protected readonly lines = inject(LineSelectionStore);
  private readonly summary = inject(AlertSummaryStore);
  private readonly dialog = inject(Dialog);
  private readonly injector = inject(Injector);

  protected readonly lineFilter = signal('');
  protected readonly onlyPending = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly now = computed(() => this.feed.checkedAt() + this.feed.clockOffsetMs());
  protected readonly visible = computed(() => {
    const alerts = this.feed.alerts();
    return this.onlyPending() ? alerts.filter((alert) => !alert.acknowledgedAt) : alerts;
  });
  protected readonly summaryText = linkedSignal<{ failed: boolean; text: string }, string>({
    source: () => ({ failed: this.feed.status() === 'error', text: this.describeAlerts() }),
    computation: (current, previous) => (current.failed ? (previous?.value ?? '') : current.text),
  });

  private describeAlerts(): string {
    if (this.feed.status() !== 'ready') {
      return '';
    }
    const total = this.feed.total();
    if (total === 0) {
      return 'Sin alertas activas.';
    }
    const pending = this.feed.alerts().filter((alert) => !alert.acknowledgedAt).length;
    const opened = total === 1 ? '1 alerta activa' : `${total} alertas activas`;
    return `${opened} · ${pending} sin atender`;
  }

  constructor() {
    effect(() => {
      const lineId = this.lineFilter() || null;
      untracked(() => this.feed.watch(lineId));
    });
  }

  protected label(alert: AlertResponse): string {
    return busLabel(alert.internalNumber);
  }

  protected async acknowledge(alert: AlertResponse): Promise<void> {
    this.notice.set(null);
    const saved = await openAcknowledgeAlert(this.dialog, alert);
    if (saved) {
      this.feed.replace(saved);
      this.notice.set(`Alerta del ${busLabel(saved.internalNumber)} marcada como atendida.`);
    }
    focusFirstAfterRender(this.injector, [
      `alerta-${alert.id}-atender`,
      `alerta-${alert.id}-mapa`,
      'aviso-alertas',
      'lista-alertas',
    ]);
    this.feed.refresh();
    this.summary.refresh();
  }
}
