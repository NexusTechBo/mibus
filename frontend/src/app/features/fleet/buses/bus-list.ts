import { Dialog } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { BusResponse } from '../../../api/models/bus-response';
import { BusStatus } from '../../../api/models/bus-status';
import { BusesService } from '../../../api/services/buses.service';
import { ReportsService } from '../../../api/services/reports.service';
import { canManageFleet } from '../../../core/auth/roles';
import { SessionStore } from '../../../core/auth/session.store';
import { LineSelectionStore } from '../../../core/lines/line-selection.store';
import { DIRECTION_LABELS } from '../../../shared/format/direction';
import { formatCount } from '../../../shared/format/number';
import { todayTripsExtras } from '../../../core/reports/today-trips-feed';
import { LaPazPipe } from '../../../shared/format/format.pipes';
import { problemMessage } from '../../../shared/forms/problem-details';
import { debouncedSearch } from '../../../shared/ui/debounced';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import { EmptyState } from '../../../shared/ui/empty-state';
import { Icon } from '../../../shared/ui/icon';
import { Pager } from '../../../shared/ui/pager';
import {
  BUS_STATUS_CLASSES,
  BUS_STATUS_LABELS,
  PAGE_SIZE,
  VEHICLE_TYPE_LABELS,
} from '../fleet-labels';
import { BusFormData, BusFormDialog } from './bus-form-dialog';

type StatusFilter = 'all' | BusStatus;

@Component({
  selector: 'app-bus-list',
  imports: [RouterLink, Icon, Pager, EmptyState, LaPazPipe],
  template: `
    <section class="flex flex-col gap-4" aria-labelledby="buses-titulo">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="buses-titulo" class="text-xl font-bold">Buses</h2>
          @if (page()) {
            <p class="text-sm text-muted">{{ countLabel() }}</p>
          }
        </div>
        @if (canManage()) {
          <button type="button" class="btn btn-primary" (click)="create()">
            <app-icon name="plus" [size]="18" />
            Registrar bus
          </button>
        }
      </div>

      <div aria-live="polite">
        @if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
      </div>

      <div class="card flex flex-col">
        <div class="flex flex-wrap items-end gap-3 border-b border-divider p-4">
          <label class="flex min-w-48 grow flex-col gap-1.5">
            <span class="field-label">Buscar</span>
            <span class="relative">
              <app-icon
                name="search"
                [size]="18"
                class="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-muted"
              />
              <input
                type="search"
                class="field-input pl-9"
                placeholder="Placa o número interno"
                [value]="search()"
                (input)="search.set($any($event.target).value)"
              />
            </span>
          </label>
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
            <span class="field-label">Estado</span>
            <select class="field-input" (change)="statusFilter.set($any($event.target).value)">
              @for (option of statusOptions; track option.value) {
                <option [value]="option.value" [selected]="option.value === statusFilter()">
                  {{ option.label }}
                </option>
              }
            </select>
          </label>
        </div>

        @if (busesResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="busesResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (page(); as result) {
          @if (result.items.length === 0) {
            @if (hasFilters()) {
              <app-empty-state
                heading="Ningún bus coincide con los filtros"
                description="Pruebe con otra placa o número interno, o quite los filtros."
              >
                <button type="button" class="btn btn-secondary" (click)="clearFilters()">
                  Quitar filtros
                </button>
              </app-empty-state>
            } @else {
              <app-empty-state
                icon="bus"
                [heading]="emptyHeading()"
                [description]="
                  canManage()
                    ? 'Registre el primero para que sus choferes puedan iniciar turno con él.'
                    : 'El administrador de la central registra los buses.'
                "
              >
                @if (canManage()) {
                  <button type="button" class="btn btn-primary" (click)="create()">
                    <app-icon name="plus" [size]="18" />
                    Registrar el primer bus
                  </button>
                }
              </app-empty-state>
            }
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[820px]">
                <caption class="sr-only">
                  Buses de la central
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Interno</th>
                    <th scope="col">Placa</th>
                    <th scope="col">Línea</th>
                    <th scope="col">Propietario</th>
                    <th scope="col">Chofer de turno</th>
                    <th scope="col" class="text-right">Vueltas hoy</th>
                    <th scope="col">Estado</th>
                  </tr>
                </thead>
                <tbody>
                  @for (bus of result.items; track bus.id) {
                    <tr class="hover:bg-background">
                      <th scope="row" class="px-3 py-3 font-semibold">
                        <a
                          class="text-primary underline-offset-2 hover:underline"
                          [routerLink]="['/flota/buses', bus.id]"
                          [attr.aria-label]="'Bus ' + bus.internalNumber + ', ver ficha'"
                          >{{ bus.internalNumber }}</a
                        >
                      </th>
                      <td class="font-mono">{{ bus.plate }}</td>
                      <td>{{ bus.lineCode }}</td>
                      <td [class.text-muted]="!bus.ownerName">{{ bus.ownerName ?? '—' }}</td>
                      <td>
                        @if (bus.activeShift; as shift) {
                          <span class="flex flex-col">
                            <span class="font-medium">{{ shift.driverName }}</span>
                            <span class="text-xs text-muted"
                              >{{ directionLabels[shift.direction] }} · desde
                              {{ shift.startedAt | laPaz: 'time' }}</span
                            >
                          </span>
                        } @else {
                          <span class="text-muted">Sin turno</span>
                        }
                      </td>
                      <td class="text-right">
                        @if (todayByBus(); as trips) {
                          <span class="font-semibold">{{
                            trips.get(bus.id)?.completed ?? '0'
                          }}</span>
                          @if (trips.get(bus.id)?.extras; as extras) {
                            <span class="block text-xs whitespace-nowrap text-muted">{{
                              extras
                            }}</span>
                          }
                        } @else {
                          <span class="text-muted">—</span>
                        }
                      </td>
                      <td>
                        <span class="chip" [class]="statusClasses[bus.status]">{{
                          statusLabels[bus.status]
                        }}</span>
                        <span class="sr-only">, {{ vehicleLabels[bus.vehicleType] }}</span>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de buses"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando buses…</p>
        }
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BusList {
  private readonly busesService = inject(BusesService);
  private readonly reports = inject(ReportsService);
  private readonly dialog = inject(Dialog);
  private readonly session = inject(SessionStore);
  protected readonly lines = inject(LineSelectionStore);

  protected readonly statusLabels = BUS_STATUS_LABELS;
  protected readonly statusClasses = BUS_STATUS_CLASSES;
  protected readonly vehicleLabels = VEHICLE_TYPE_LABELS;
  protected readonly directionLabels = DIRECTION_LABELS;
  protected readonly statusOptions: { value: StatusFilter; label: string }[] = [
    { value: 'all', label: 'Todos' },
    { value: 'Active', label: 'Activos' },
    { value: 'Workshop', label: 'En taller' },
    { value: 'Retired', label: 'De baja' },
  ];

  protected readonly canManage = computed(() => canManageFleet(this.session.role()));
  protected readonly notice = signal<string | null>(null);
  protected readonly search = signal('');
  private readonly query = debouncedSearch(this.search);
  protected readonly lineFilter = linkedSignal(() => this.lines.selectedLineId() ?? '');
  protected readonly statusFilter = signal<StatusFilter>('all');

  private readonly filters = computed(() => ({
    lineId: this.lineFilter() || undefined,
    status: this.statusFilter() === 'all' ? undefined : (this.statusFilter() as BusStatus),
    q: this.query() || undefined,
  }));
  protected readonly pageNumber = linkedSignal({ source: this.filters, computation: () => 1 });

  protected readonly busesResource = rxResource({
    params: () => ({ ...this.filters(), page: this.pageNumber(), pageSize: PAGE_SIZE }),
    stream: ({ params }) => this.busesService.listBuses(params),
  });

  private readonly todayResource = rxResource({
    params: () => ({ lineId: this.lineFilter() || undefined }),
    stream: ({ params }) => this.reports.getTodayReport(params),
  });
  protected readonly todayByBus = computed(() =>
    this.todayResource.hasValue()
      ? new Map(
          this.todayResource
            .value()
            .byBus.map((item) => [
              item.busId,
              { completed: formatCount(item.completedTrips), extras: todayTripsExtras(item) },
            ]),
        )
      : null,
  );

  protected readonly page = computed(() =>
    this.busesResource.hasValue() ? this.busesResource.value() : undefined,
  );
  protected readonly errorMessage = computed(() => problemMessage(this.busesResource.error()));
  protected readonly hasFilters = computed(
    () => this.search().trim() !== '' || this.statusFilter() !== 'all',
  );
  protected readonly selectedLineCode = computed(
    () => this.lines.lines().find((line) => line.id === this.lineFilter())?.code ?? null,
  );
  protected readonly countLabel = computed(() => {
    const total = this.page()?.total ?? 0;
    const code = this.selectedLineCode();
    const buses = total === 1 ? '1 bus' : `${total} buses`;
    return code ? `${buses} en la línea ${code}` : buses;
  });
  protected readonly emptyHeading = computed(() => {
    const code = this.selectedLineCode();
    return code ? `Aún no hay buses en la línea ${code}` : 'Aún no hay buses registrados';
  });

  protected clearFilters(): void {
    this.search.set('');
    this.statusFilter.set('all');
  }

  protected async create(): Promise<void> {
    this.notice.set(null);
    const saved = await dialogResult(
      openPanelDialog<BusResponse, BusFormData, BusFormDialog>(this.dialog, BusFormDialog, {
        bus: null,
        defaultLineId: this.lineFilter() || this.lines.selectedLineId(),
      }),
    );
    if (saved) {
      this.notice.set(`Bus ${saved.internalNumber} registrado.`);
      this.busesResource.reload();
    }
  }
}
