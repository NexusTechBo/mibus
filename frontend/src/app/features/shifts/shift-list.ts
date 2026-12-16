import { Dialog } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { LowerCasePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { ShiftStatus } from '../../api/models/shift-status';
import { BusesService } from '../../api/services/buses.service';
import { DriversService } from '../../api/services/drivers.service';
import { ShiftsService } from '../../api/services/shifts.service';
import { canOperateShifts } from '../../core/auth/roles';
import { SessionStore } from '../../core/auth/session.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { formatDuration } from '../../shared/format/date-time';
import { DIRECTION_LABELS } from '../../shared/format/direction';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { problemMessage } from '../../shared/forms/problem-details';
import { debouncedSearch } from '../../shared/ui/debounced';
import { EmptyState } from '../../shared/ui/empty-state';
import { Icon } from '../../shared/ui/icon';
import { Pager } from '../../shared/ui/pager';
import { dateRangeError, shiftListParams } from './shift-filters';
import {
  SHIFT_PAGE_SIZE,
  SHIFT_STATUS_CLASSES,
  SHIFT_STATUS_LABELS,
  SHIFT_STATUS_OPTIONS,
} from './shift-labels';
import { openStartShift } from './start-shift-dialog';

@Component({
  selector: 'app-shift-list',
  imports: [RouterLink, Icon, Pager, EmptyState, LaPazPipe, LowerCasePipe],
  template: `
    <div class="flex flex-col gap-5">
      <header class="flex flex-wrap items-center justify-between gap-3">
        <div class="flex flex-col gap-1">
          <h1 class="text-[28px] font-bold tracking-tight">Turnos</h1>
          @if (page(); as result) {
            <p class="text-sm text-muted">
              {{ result.total === 1 ? '1 turno' : result.total + ' turnos' }}
              {{ lineCode() ? 'en la línea ' + lineCode() : 'en todas las líneas' }}
            </p>
          }
        </div>
        @if (canOperate()) {
          <button type="button" class="btn btn-primary" (click)="start()">
            <app-icon name="plus" [size]="18" />
            Abrir turno
          </button>
        }
      </header>

      <div aria-live="polite">
        @if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
      </div>

      <div class="card flex flex-col">
        <div class="flex flex-col gap-3 border-b border-divider p-4">
          <div class="flex flex-wrap items-end gap-3">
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
                  placeholder="Interno, placa o chofer"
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
            <label class="flex flex-col gap-1.5">
              <span class="field-label">Desde</span>
              <input
                type="date"
                class="field-input"
                [value]="fromFilter()"
                [attr.aria-invalid]="rangeError() !== null"
                [attr.aria-describedby]="rangeError() ? 'rango-error' : null"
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
                [attr.aria-describedby]="rangeError() ? 'rango-error' : null"
                (change)="toFilter.set($any($event.target).value)"
              />
            </label>
          </div>
          <p class="text-xs text-muted">Fechas de inicio del turno, en hora de Bolivia.</p>
          @if (rangeError(); as message) {
            <p id="rango-error" class="field-error" role="alert">{{ message }}</p>
          }
          @if (busFilter() || driverFilter()) {
            <div class="flex flex-wrap gap-2">
              @if (busFilter()) {
                <span class="chip gap-2 bg-primary-soft py-1 text-primary-dark">
                  {{ busFilterLabel() }}
                  <button
                    type="button"
                    class="rounded-full hover:bg-surface"
                    [attr.aria-label]="'Quitar el filtro ' + busFilterLabel()"
                    (click)="busFilter.set('')"
                  >
                    <app-icon name="close" [size]="14" />
                  </button>
                </span>
              }
              @if (driverFilter()) {
                <span class="chip gap-2 bg-primary-soft py-1 text-primary-dark">
                  {{ driverFilterLabel() }}
                  <button
                    type="button"
                    class="rounded-full hover:bg-surface"
                    [attr.aria-label]="'Quitar el filtro ' + driverFilterLabel()"
                    (click)="driverFilter.set('')"
                  >
                    <app-icon name="close" [size]="14" />
                  </button>
                </span>
              }
            </div>
          }
        </div>

        @if (shiftsResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="shiftsResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (rangeError()) {
          <p class="p-4 text-sm text-muted">Corrija las fechas para ver los turnos.</p>
        } @else if (page(); as result) {
          @if (result.items.length === 0) {
            @if (hasFilters()) {
              <app-empty-state
                heading="Ningún turno coincide con los filtros"
                description="Pruebe con otras fechas o quite los filtros."
              >
                <button type="button" class="btn btn-secondary" (click)="clearFilters()">
                  Quitar filtros
                </button>
              </app-empty-state>
            } @else {
              <app-empty-state
                icon="clock"
                [heading]="
                  lineCode() ? 'Aún no hay turnos en la línea ' + lineCode() : 'Aún no hay turnos'
                "
                description="Los choferes abren su turno desde la app al salir con el bus. Si alguno no puede, ábralo desde aquí."
              >
                @if (canOperate()) {
                  <button type="button" class="btn btn-primary" (click)="start()">
                    <app-icon name="plus" [size]="18" />
                    Abrir un turno
                  </button>
                }
              </app-empty-state>
            }
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[820px]">
                <caption class="sr-only">
                  Turnos
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Bus</th>
                    <th scope="col">Chofer</th>
                    <th scope="col">Línea</th>
                    <th scope="col">Inicio</th>
                    <th scope="col">Duración</th>
                    <th scope="col">Vueltas</th>
                    <th scope="col">Estado</th>
                  </tr>
                </thead>
                <tbody>
                  @for (shift of result.items; track shift.id) {
                    <tr class="hover:bg-background">
                      <th scope="row" class="px-3 py-3">
                        <a
                          class="font-semibold text-primary underline-offset-2 hover:underline"
                          [routerLink]="['/turnos', shift.id]"
                          [attr.aria-label]="
                            'Turno del bus ' +
                            shift.bus.internalNumber +
                            ' con ' +
                            shift.driver.fullName +
                            ', ver detalle'
                          "
                          >Bus {{ shift.bus.internalNumber }}</a
                        >
                        <span class="block font-mono text-xs font-normal text-muted">{{
                          shift.bus.plate
                        }}</span>
                      </th>
                      <td>{{ shift.driver.fullName }}</td>
                      <td>{{ shift.line.code }}</td>
                      <td class="whitespace-nowrap">{{ shift.startedAt | laPaz }}</td>
                      <td class="whitespace-nowrap">
                        {{ duration(shift.startedAt, shift.endedAt) }}
                      </td>
                      <td>
                        {{ shift.tripCount }}
                        @if (shift.status === 'Active' && shift.currentDirection) {
                          <span class="block text-xs text-muted"
                            >ahora de
                            {{ directionLabels[shift.currentDirection] | lowercase }}</span
                          >
                        }
                      </td>
                      <td>
                        <span class="chip" [class]="statusClasses[shift.status]">{{
                          statusLabels[shift.status]
                        }}</span>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de turnos"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando turnos…</p>
        }
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShiftList {
  private readonly shiftsService = inject(ShiftsService);
  private readonly busesService = inject(BusesService);
  private readonly driversService = inject(DriversService);
  private readonly dialog = inject(Dialog);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);
  protected readonly lines = inject(LineSelectionStore);

  readonly lineId = input<string | undefined>();
  readonly busId = input<string | undefined>();
  readonly driverId = input<string | undefined>();

  protected readonly statusLabels = SHIFT_STATUS_LABELS;
  protected readonly statusClasses = SHIFT_STATUS_CLASSES;
  protected readonly statusOptions = SHIFT_STATUS_OPTIONS;
  protected readonly directionLabels = DIRECTION_LABELS;

  protected readonly canOperate = computed(() => canOperateShifts(this.session.role()));
  protected readonly notice = signal<string | null>(null);
  protected readonly search = signal('');
  private readonly query = debouncedSearch(this.search);
  private readonly selectedLine = computed(() => this.lines.selectedLineId() ?? '');
  protected readonly lineFilter = linkedSignal<
    { param: string | undefined; selected: string },
    string
  >({
    source: () => ({ param: this.lineId(), selected: this.selectedLine() }),
    computation: (source, previous) =>
      !previous || previous.source.param !== source.param
        ? (source.param ?? source.selected)
        : source.selected,
  });
  protected readonly busFilter = linkedSignal(() => this.busId() ?? '');
  protected readonly driverFilter = linkedSignal(() => this.driverId() ?? '');
  protected readonly statusFilter = signal<'all' | ShiftStatus>('all');
  protected readonly fromFilter = signal('');
  protected readonly toFilter = signal('');

  private readonly filters = computed(() => ({
    status: this.statusFilter(),
    lineId: this.lineFilter(),
    busId: this.busFilter(),
    driverId: this.driverFilter(),
    from: this.fromFilter(),
    to: this.toFilter(),
    q: this.query(),
  }));
  protected readonly rangeError = computed(() => dateRangeError(this.filters()));
  protected readonly pageNumber = linkedSignal({ source: this.filters, computation: () => 1 });

  protected readonly shiftsResource = rxResource({
    params: () =>
      this.rangeError()
        ? undefined
        : shiftListParams(this.filters(), this.pageNumber(), SHIFT_PAGE_SIZE),
    stream: ({ params }) => this.shiftsService.listShifts(params),
  });

  private readonly busResource = rxResource({
    params: () => this.busFilter() || undefined,
    stream: ({ params }) => this.busesService.getBus({ id: params }),
  });

  private readonly driverResource = rxResource({
    params: () => this.driverFilter() || undefined,
    stream: ({ params }) => this.driversService.getDriver({ id: params }),
  });

  protected readonly page = computed(() =>
    this.shiftsResource.hasValue() ? this.shiftsResource.value() : undefined,
  );
  protected readonly errorMessage = computed(() => problemMessage(this.shiftsResource.error()));
  protected readonly lineCode = computed(
    () => this.lines.lines().find((line) => line.id === this.lineFilter())?.code ?? null,
  );
  protected readonly busFilterLabel = computed(() =>
    this.busResource.hasValue() ? `Bus ${this.busResource.value().internalNumber}` : 'Un bus',
  );
  protected readonly driverFilterLabel = computed(() =>
    this.driverResource.hasValue() ? this.driverResource.value().fullName : 'Un chofer',
  );
  protected readonly hasFilters = computed(() => {
    const filters = this.filters();
    return (
      this.search().trim() !== '' ||
      filters.lineId !== this.selectedLine() ||
      filters.status !== 'all' ||
      filters.busId !== '' ||
      filters.driverId !== '' ||
      filters.from !== '' ||
      filters.to !== ''
    );
  });

  protected duration(startedAt: string, endedAt: string | null): string {
    return formatDuration(startedAt, endedAt);
  }

  protected clearFilters(): void {
    this.search.set('');
    this.lineFilter.set(this.selectedLine());
    this.statusFilter.set('all');
    this.busFilter.set('');
    this.driverFilter.set('');
    this.fromFilter.set('');
    this.toFilter.set('');
  }

  protected async start(): Promise<void> {
    this.notice.set(null);
    const shift = await openStartShift(this.dialog, this.lineFilter() || null);
    if (shift) {
      await this.router.navigate(['/turnos', shift.id], {
        state: {
          notice: `Turno abierto: bus ${shift.bus.internalNumber} con ${shift.driver.fullName}.`,
        },
      });
    }
  }
}
