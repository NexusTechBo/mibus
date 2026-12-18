import { Dialog } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  Injector,
  linkedSignal,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { AlertResponse } from '../../api/models/alert-response';
import { AlertStatus } from '../../api/models/alert-status';
import { AlertType } from '../../api/models/alert-type';
import { AlertsService } from '../../api/services/alerts.service';
import { AlertSummaryStore } from '../../core/alerts/alert-summary.store';
import { SessionStore } from '../../core/auth/session.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { problemMessage } from '../../shared/forms/problem-details';
import { EmptyState } from '../../shared/ui/empty-state';
import { focusFirstAfterRender } from '../../shared/ui/focus';
import { Pager } from '../../shared/ui/pager';
import { busLabel } from '../monitoring/labels';
import { openAcknowledgeAlert } from './acknowledge-dialog';
import {
  AcknowledgedFilter,
  ALERT_HISTORY_PAGE_SIZE,
  alertDateRangeError,
  alertHistoryParams,
  EMPTY_ALERT_FILTERS,
} from './alert-filters';
import {
  acknowledgementText,
  ALERT_TYPE_LABELS,
  ALERT_TYPES,
  alertElapsed,
  closeText,
} from './alert-labels';

@Component({
  selector: 'app-alert-history',
  imports: [RouterLink, EmptyState, Pager, LaPazPipe],
  template: `
    <div class="flex flex-col gap-4">
      <div aria-live="polite">
        @if (notice(); as message) {
          <p id="aviso-historial-alertas" class="alert-info" role="status" tabindex="-1">
            {{ message }}
          </p>
        }
      </div>

      <div id="historial-alertas" class="card flex flex-col" tabindex="-1">
        <div class="flex flex-col gap-3 border-b border-divider p-4">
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
            <label class="flex flex-col gap-1.5">
              <span class="field-label">Tipo</span>
              <select class="field-input" (change)="typeFilter.set($any($event.target).value)">
                <option value="all" [selected]="typeFilter() === 'all'">Todos los tipos</option>
                @for (type of types; track type) {
                  <option [value]="type" [selected]="type === typeFilter()">
                    {{ typeLabels[type] }}
                  </option>
                }
              </select>
            </label>
            <label class="flex flex-col gap-1.5">
              <span class="field-label">Estado</span>
              <select class="field-input" (change)="statusFilter.set($any($event.target).value)">
                <option value="all" [selected]="statusFilter() === 'all'">
                  Abiertas y cerradas
                </option>
                <option value="Open" [selected]="statusFilter() === 'Open'">Abiertas</option>
                <option value="Closed" [selected]="statusFilter() === 'Closed'">Cerradas</option>
              </select>
            </label>
            <label class="flex flex-col gap-1.5">
              <span class="field-label">Atención</span>
              <select
                class="field-input"
                (change)="acknowledgedFilter.set($any($event.target).value)"
              >
                <option value="all" [selected]="acknowledgedFilter() === 'all'">Todas</option>
                <option value="yes" [selected]="acknowledgedFilter() === 'yes'">Atendidas</option>
                <option value="no" [selected]="acknowledgedFilter() === 'no'">Sin atender</option>
              </select>
            </label>
            <label class="flex flex-col gap-1.5">
              <span class="field-label">Desde</span>
              <input
                type="date"
                class="field-input"
                [value]="fromFilter()"
                [attr.aria-invalid]="rangeError() !== null"
                [attr.aria-describedby]="rangeError() ? 'alertas-rango-error' : null"
                (change)="fromFilter.set($any($event.target).value)"
              />
            </label>
            <label class="flex flex-col gap-1.5">
              <span class="field-label">Hasta</span>
              <input
                type="date"
                class="field-input"
                [value]="toFilter()"
                [attr.aria-invalid]="rangeError() !== null"
                [attr.aria-describedby]="rangeError() ? 'alertas-rango-error' : null"
                (change)="toFilter.set($any($event.target).value)"
              />
            </label>
          </div>
          <p class="text-xs text-muted">Fechas en que se abrió la alerta, en hora de Bolivia.</p>
          @if (rangeError(); as message) {
            <p id="alertas-rango-error" class="field-error" role="alert">{{ message }}</p>
          }
        </div>

        @if (alertsResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="alertsResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (rangeError()) {
          <p class="p-4 text-sm text-muted">Corrija las fechas para ver las alertas.</p>
        } @else if (page(); as result) {
          @if (result.items.length === 0) {
            @if (hasFilters()) {
              <app-empty-state
                heading="Ninguna alerta coincide con los filtros"
                description="Pruebe con otras fechas o quite los filtros."
              >
                <button type="button" class="btn btn-secondary" (click)="clearFilters()">
                  Quitar filtros
                </button>
              </app-empty-state>
            } @else {
              <app-empty-state
                icon="check"
                heading="Aún no hay alertas"
                description="Aquí quedan todas las alertas de la central: cuándo empezaron, cómo se cerraron y quién las atendió."
              />
            }
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[820px]">
                <caption class="sr-only">
                  Historial de alertas
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Alerta</th>
                    <th scope="col">Bus</th>
                    <th scope="col">Línea</th>
                    <th scope="col">Chofer</th>
                    <th scope="col">Inicio</th>
                    <th scope="col">Duración</th>
                    <th scope="col">Estado</th>
                    <th scope="col">Atención</th>
                  </tr>
                </thead>
                <tbody>
                  @for (alert of result.items; track alert.id) {
                    <tr class="hover:bg-background">
                      <th scope="row" class="px-3 py-3 font-semibold">
                        {{ typeLabels[alert.type] }}
                        @if (alert.landmarkName) {
                          <span class="block text-xs font-normal text-muted"
                            >Cerca de {{ alert.landmarkName }}</span
                          >
                        }
                      </th>
                      <td>
                        {{ label(alert) }}
                        <span class="block font-mono text-xs text-muted">{{ alert.plate }}</span>
                      </td>
                      <td>{{ alert.lineCode }}</td>
                      <td>{{ alert.driver.fullName }}</td>
                      <td class="whitespace-nowrap">{{ alert.startedAt | laPaz }}</td>
                      <td class="whitespace-nowrap">{{ elapsed(alert) }}</td>
                      <td>
                        @if (alert.status === 'Open') {
                          <span class="chip bg-danger-bg text-danger">Abierta</span>
                          <a
                            class="btn-link block text-xs"
                            routerLink="/monitoreo"
                            [queryParams]="{ linea: alert.lineId, bus: alert.busId }"
                            [attr.aria-label]="'Ver en el mapa el ' + label(alert)"
                            >Ver en el mapa</a
                          >
                        } @else {
                          <span class="text-sm">{{ closed(alert) }}</span>
                          <a
                            class="btn-link block text-xs"
                            [routerLink]="['/turnos', alert.shiftId]"
                            [attr.aria-label]="'Ver el turno del ' + label(alert)"
                            >Ver el turno</a
                          >
                        }
                      </td>
                      <td>
                        @if (acknowledgement(alert); as text) {
                          <span class="text-sm">{{ text }}</span>
                          @if (alert.note; as note) {
                            <span class="block text-xs text-muted">«{{ note }}»</span>
                          }
                        } @else {
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [id]="'alerta-' + alert.id + '-atender'"
                            [attr.aria-label]="'Atender la alerta del ' + label(alert)"
                            (click)="acknowledge(alert)"
                          >
                            Atender
                          </button>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de alertas"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando alertas…</p>
        }
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertHistory {
  private readonly alertsService = inject(AlertsService);
  private readonly summary = inject(AlertSummaryStore);
  private readonly dialog = inject(Dialog);
  private readonly session = inject(SessionStore);
  private readonly injector = inject(Injector);
  protected readonly lines = inject(LineSelectionStore);

  protected readonly types = ALERT_TYPES;
  protected readonly typeLabels = ALERT_TYPE_LABELS;
  protected readonly notice = signal<string | null>(null);
  protected readonly lineFilter = signal(EMPTY_ALERT_FILTERS.lineId);
  protected readonly typeFilter = signal<'all' | AlertType>(EMPTY_ALERT_FILTERS.type);
  protected readonly statusFilter = signal<'all' | AlertStatus>(EMPTY_ALERT_FILTERS.status);
  protected readonly acknowledgedFilter = signal<AcknowledgedFilter>(
    EMPTY_ALERT_FILTERS.acknowledged,
  );
  protected readonly fromFilter = signal(EMPTY_ALERT_FILTERS.from);
  protected readonly toFilter = signal(EMPTY_ALERT_FILTERS.to);

  private readonly filters = computed(() => ({
    lineId: this.lineFilter(),
    type: this.typeFilter(),
    status: this.statusFilter(),
    acknowledged: this.acknowledgedFilter(),
    from: this.fromFilter(),
    to: this.toFilter(),
  }));
  protected readonly rangeError = computed(() => alertDateRangeError(this.filters()));
  protected readonly pageNumber = linkedSignal({ source: this.filters, computation: () => 1 });

  protected readonly alertsResource = rxResource({
    params: () =>
      this.rangeError()
        ? undefined
        : alertHistoryParams(this.filters(), this.pageNumber(), ALERT_HISTORY_PAGE_SIZE),
    stream: ({ params }) => this.alertsService.listAlerts(params),
  });

  protected readonly page = computed(() =>
    this.alertsResource.hasValue() ? this.alertsResource.value() : undefined,
  );
  protected readonly errorMessage = computed(() => problemMessage(this.alertsResource.error()));
  protected readonly hasFilters = computed(() => {
    const filters = this.filters();
    return (Object.keys(EMPTY_ALERT_FILTERS) as (keyof typeof filters)[]).some(
      (key) => filters[key] !== EMPTY_ALERT_FILTERS[key],
    );
  });

  protected label(alert: AlertResponse): string {
    return busLabel(alert.internalNumber);
  }

  protected elapsed(alert: AlertResponse): string {
    return alertElapsed(alert, Date.now() + this.session.serverClockOffsetMs());
  }

  protected closed(alert: AlertResponse): string {
    return closeText(alert);
  }

  protected acknowledgement(alert: AlertResponse): string | null {
    return acknowledgementText(alert);
  }

  protected clearFilters(): void {
    this.lineFilter.set(EMPTY_ALERT_FILTERS.lineId);
    this.typeFilter.set(EMPTY_ALERT_FILTERS.type);
    this.statusFilter.set(EMPTY_ALERT_FILTERS.status);
    this.acknowledgedFilter.set(EMPTY_ALERT_FILTERS.acknowledged);
    this.fromFilter.set(EMPTY_ALERT_FILTERS.from);
    this.toFilter.set(EMPTY_ALERT_FILTERS.to);
  }

  protected async acknowledge(alert: AlertResponse): Promise<void> {
    this.notice.set(null);
    const saved = await openAcknowledgeAlert(this.dialog, alert);
    if (saved) {
      this.notice.set(`Alerta del ${busLabel(saved.internalNumber)} marcada como atendida.`);
    }
    focusFirstAfterRender(
      this.injector,
      saved
        ? ['aviso-historial-alertas', 'historial-alertas']
        : [`alerta-${alert.id}-atender`, 'historial-alertas'],
    );
    this.alertsResource.reload();
    this.summary.refresh();
  }
}
