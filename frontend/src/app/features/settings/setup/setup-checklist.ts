import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { forkJoin, map, Observable } from 'rxjs';
import { BusesService } from '../../../api/services/buses.service';
import { DriversService } from '../../../api/services/drivers.service';
import { FaresService } from '../../../api/services/fares.service';
import { LinesService } from '../../../api/services/lines.service';
import { OwnersService } from '../../../api/services/owners.service';
import { RoutesService } from '../../../api/services/routes.service';
import { UsersService } from '../../../api/services/users.service';
import { problemMessage } from '../../../shared/forms/problem-details';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../../shared/paging/all-pages';
import { Icon } from '../../../shared/ui/icon';
import { SetupData, setupProgress, setupSteps } from './setup-steps';

@Component({
  selector: 'app-setup-checklist',
  imports: [RouterLink, Icon],
  template: `
    <section class="flex flex-col gap-4" aria-labelledby="primeros-pasos-titulo">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="primeros-pasos-titulo" class="text-xl font-bold">Primeros pasos</h2>
          @if (progress(); as value) {
            <p class="text-sm text-muted">
              {{ value.done }} de {{ value.total }} pasos obligatorios completos
            </p>
          }
        </div>
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="dataResource.isLoading()"
          (click)="dataResource.reload()"
        >
          Actualizar
        </button>
      </div>

      @if (dataResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-4" role="alert">
          <p class="alert-danger">{{ errorMessage() }}</p>
          <button type="button" class="btn btn-secondary" (click)="dataResource.reload()">
            Reintentar
          </button>
        </div>
      } @else if (steps(); as items) {
        @if (progress(); as value) {
          @if (value.done === value.total) {
            <p class="alert-info" role="status">
              La central está lista para operar: los choferes ya pueden iniciar turnos y los
              pasajeros ver los buses.
            </p>
          }
        }
        <ol class="card flex flex-col divide-y divide-divider">
          @for (step of items; track step.id; let index = $index) {
            <li class="flex flex-wrap items-start gap-3 p-4" [attr.data-step]="step.id">
              <span
                class="flex size-8 shrink-0 items-center justify-center rounded-full text-sm font-bold"
                [class]="
                  step.done ? 'bg-occupancy-empty-bg text-occupancy-empty' : 'bg-divider text-label'
                "
                aria-hidden="true"
              >
                @if (step.done) {
                  <app-icon name="check" [size]="18" />
                } @else {
                  {{ index + 1 }}
                }
              </span>
              <div class="flex min-w-0 flex-1 basis-64 flex-col gap-1">
                <h3 class="font-semibold">
                  {{ step.title }}
                  @if (step.optional) {
                    <span class="text-sm font-normal text-muted">(opcional)</span>
                  }
                  <span class="sr-only">{{ step.done ? ': completo' : ': pendiente' }}</span>
                </h3>
                <p class="text-sm text-muted">{{ step.description }}</p>
                @if (step.pending.length > 0) {
                  <ul class="list-disc pl-5 text-sm text-label">
                    @for (item of step.pending; track item) {
                      <li>{{ item }}</li>
                    }
                  </ul>
                }
              </div>
              <a
                class="btn btn-sm"
                [class]="step.done ? 'btn-secondary' : 'btn-primary'"
                [routerLink]="step.link"
                >{{ step.linkLabel }}</a
              >
            </li>
          }
        </ol>
      } @else {
        <p class="text-sm text-muted" role="status">Revisando la configuración…</p>
      }
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SetupChecklist {
  private readonly lines = inject(LinesService);
  private readonly routes = inject(RoutesService);
  private readonly fares = inject(FaresService);
  private readonly owners = inject(OwnersService);
  private readonly buses = inject(BusesService);
  private readonly drivers = inject(DriversService);
  private readonly users = inject(UsersService);

  protected readonly dataResource = rxResource({
    stream: (): Observable<SetupData> =>
      forkJoin({
        activeLines: fetchAllPages((page) =>
          this.lines.listLines({ active: true, page, pageSize: MAX_PAGE_SIZE }),
        ),
        publishedRoutes: fetchAllPages((page) =>
          this.routes.listRoutes({ status: 'Published', page, pageSize: MAX_PAGE_SIZE }),
        ),
        fareTables: fetchAllPages((page) =>
          this.fares.listFareTables({ page, pageSize: MAX_PAGE_SIZE }),
        ),
        ownerCount: this.owners.listOwners({ pageSize: 1 }).pipe(map((result) => result.total)),
        activeBusCount: this.buses
          .listBuses({ status: 'Active', pageSize: 1 })
          .pipe(map((result) => result.total)),
        activeDriverCount: this.drivers
          .listDrivers({ status: 'Active', pageSize: 1 })
          .pipe(map((result) => result.total)),
        userCount: this.users.listUsers({ pageSize: 1 }).pipe(map((result) => result.total)),
      }),
  });

  protected readonly steps = computed(() =>
    this.dataResource.hasValue() ? setupSteps(this.dataResource.value()) : undefined,
  );
  protected readonly progress = computed(() => {
    const steps = this.steps();
    return steps ? setupProgress(steps) : undefined;
  });
  protected readonly errorMessage = computed(() => problemMessage(this.dataResource.error()));
}
