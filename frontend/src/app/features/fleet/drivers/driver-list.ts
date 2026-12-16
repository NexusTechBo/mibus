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
import { DriverResponse } from '../../../api/models/driver-response';
import { DriverStatus } from '../../../api/models/driver-status';
import { DriversService } from '../../../api/services/drivers.service';
import { canManageFleet } from '../../../core/auth/roles';
import { SessionStore } from '../../../core/auth/session.store';
import { laPazToday } from '../../../shared/format/date-time';
import { DateOnlyPipe } from '../../../shared/format/format.pipes';
import { problemMessage } from '../../../shared/forms/problem-details';
import { debouncedSearch } from '../../../shared/ui/debounced';
import { EmptyState } from '../../../shared/ui/empty-state';
import { Icon } from '../../../shared/ui/icon';
import { Pager } from '../../../shared/ui/pager';
import { DRIVER_STATUS_CLASSES, DRIVER_STATUS_LABELS, PAGE_SIZE } from '../fleet-labels';
import { openDriverForm, showPin } from './driver-dialogs';
import { LICENSE_WARNING_DAYS, licenseStatus, LicenseStatus } from './license';

type StatusFilter = 'all' | DriverStatus;

interface DriverRow {
  driver: DriverResponse;
  license: LicenseStatus;
}

@Component({
  selector: 'app-driver-list',
  imports: [RouterLink, Icon, Pager, EmptyState, DateOnlyPipe],
  template: `
    <section class="flex flex-col gap-4" aria-labelledby="choferes-titulo">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="choferes-titulo" class="text-xl font-bold">Choferes</h2>
          @if (page(); as result) {
            <p class="text-sm text-muted">
              {{ result.total === 1 ? '1 chofer' : result.total + ' choferes' }}
              {{ expiringOnly() ? 'con la licencia vencida o por vencer' : '' }}
            </p>
          }
        </div>
        @if (canManage()) {
          <button type="button" class="btn btn-primary" (click)="create()">
            <app-icon name="plus" [size]="18" />
            Registrar chofer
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
                placeholder="Nombre o CI"
                [value]="search()"
                (input)="search.set($any($event.target).value)"
              />
            </span>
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
          <label class="flex min-h-11 items-center gap-2 text-sm">
            <input
              type="checkbox"
              class="size-5 accent-primary"
              [checked]="expiringOnly()"
              (change)="expiringOnly.set($any($event.target).checked)"
            />
            Licencias vencidas o por vencer ({{ warningDays }} días)
          </label>
        </div>

        @if (driversResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="driversResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (page(); as result) {
          @if (rows().length === 0) {
            @if (expiringOnly() && !hasFilters()) {
              <app-empty-state
                icon="check"
                heading="Ninguna licencia vence en los próximos {{ warningDays }} días"
                description="Cuando una licencia esté por vencer aparecerá aquí."
              />
            } @else if (hasFilters()) {
              <app-empty-state
                heading="Ningún chofer coincide con los filtros"
                description="Pruebe con otro nombre o CI, o quite los filtros."
              >
                <button type="button" class="btn btn-secondary" (click)="clearFilters()">
                  Quitar filtros
                </button>
              </app-empty-state>
            } @else {
              <app-empty-state
                icon="users"
                heading="Aún no hay choferes registrados"
                [description]="
                  canManage()
                    ? 'Registre al primero: recibirá un PIN para entrar a la app del chofer.'
                    : 'El administrador de la central registra a los choferes.'
                "
              >
                @if (canManage()) {
                  <button type="button" class="btn btn-primary" (click)="create()">
                    <app-icon name="plus" [size]="18" />
                    Registrar el primer chofer
                  </button>
                }
              </app-empty-state>
            }
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[760px]">
                <caption class="sr-only">
                  Choferes de la central
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Nombre</th>
                    <th scope="col">CI</th>
                    <th scope="col">Teléfono</th>
                    <th scope="col">Licencia</th>
                    <th scope="col">Celular</th>
                    <th scope="col">Estado</th>
                  </tr>
                </thead>
                <tbody>
                  @for (row of rows(); track row.driver.id) {
                    <tr class="hover:bg-background">
                      <th scope="row" class="px-3 py-3 font-semibold">
                        <a
                          class="text-primary underline-offset-2 hover:underline"
                          [routerLink]="['/flota/choferes', row.driver.id]"
                          >{{ row.driver.fullName }}</a
                        >
                      </th>
                      <td class="font-mono">{{ row.driver.ci }}</td>
                      <td>{{ row.driver.phone }}</td>
                      <td>
                        <span class="flex flex-col gap-1">
                          <span
                            >{{ row.driver.licenseCategory }} · vence
                            {{ row.driver.licenseExpiresOn | dateOnly }}</span
                          >
                          @if (row.license.state !== 'valid') {
                            <span class="chip self-start" [class]="row.license.chipClass">{{
                              row.license.label
                            }}</span>
                          }
                        </span>
                      </td>
                      <td [class.text-muted]="!row.driver.hasDevice">
                        {{ row.driver.hasDevice ? 'Vinculado' : 'Sin vincular' }}
                      </td>
                      <td>
                        <span class="chip" [class]="statusClasses[row.driver.status]">{{
                          statusLabels[row.driver.status]
                        }}</span>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de choferes"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando choferes…</p>
        }
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DriverList {
  private readonly driversService = inject(DriversService);
  private readonly dialog = inject(Dialog);
  private readonly session = inject(SessionStore);

  protected readonly statusLabels = DRIVER_STATUS_LABELS;
  protected readonly statusClasses = DRIVER_STATUS_CLASSES;
  protected readonly warningDays = LICENSE_WARNING_DAYS;
  protected readonly statusOptions: { value: StatusFilter; label: string }[] = [
    { value: 'all', label: 'Todos' },
    { value: 'Active', label: 'Activos' },
    { value: 'Suspended', label: 'Suspendidos' },
  ];

  protected readonly canManage = computed(() => canManageFleet(this.session.role()));
  protected readonly notice = signal<string | null>(null);
  protected readonly search = signal('');
  private readonly query = debouncedSearch(this.search);
  protected readonly statusFilter = signal<StatusFilter>('all');
  protected readonly expiringOnly = signal(false);

  private readonly filters = computed(() => ({
    status: this.statusFilter() === 'all' ? undefined : (this.statusFilter() as DriverStatus),
    q: this.query() || undefined,
    licenseExpiresWithinDays: this.expiringOnly() ? LICENSE_WARNING_DAYS : undefined,
  }));
  protected readonly pageNumber = linkedSignal({ source: this.filters, computation: () => 1 });

  protected readonly driversResource = rxResource({
    params: () => ({ ...this.filters(), page: this.pageNumber(), pageSize: PAGE_SIZE }),
    stream: ({ params }) => this.driversService.listDrivers(params),
  });

  protected readonly page = computed(() =>
    this.driversResource.hasValue() ? this.driversResource.value() : undefined,
  );
  protected readonly rows = computed<DriverRow[]>(() => {
    const today = laPazToday();
    return (this.page()?.items ?? []).map((driver) => ({
      driver,
      license: licenseStatus(driver.licenseExpiresOn, today),
    }));
  });
  protected readonly errorMessage = computed(() => problemMessage(this.driversResource.error()));
  protected readonly hasFilters = computed(
    () => this.search().trim() !== '' || this.statusFilter() !== 'all',
  );

  protected clearFilters(): void {
    this.search.set('');
    this.statusFilter.set('all');
    this.expiringOnly.set(false);
  }

  protected async create(): Promise<void> {
    this.notice.set(null);
    const result = await openDriverForm(this.dialog, null);
    if (!result) {
      return;
    }
    this.driversResource.reload();
    if (result.pin) {
      await showPin(this.dialog, {
        driverName: result.driver.fullName,
        pin: result.pin,
        reason: 'created',
      });
    }
    this.notice.set(`Chofer ${result.driver.fullName} registrado.`);
  }
}
