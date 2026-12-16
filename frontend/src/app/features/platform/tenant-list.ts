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
import { Router, RouterLink } from '@angular/router';
import { PlatformTenantsService } from '../../api/services/platform-tenants.service';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { problemMessage } from '../../shared/forms/problem-details';
import { debouncedSearch } from '../../shared/ui/debounced';
import { EmptyState } from '../../shared/ui/empty-state';
import { Icon } from '../../shared/ui/icon';
import { showTemporaryPassword } from '../../shared/ui/one-time-secret-dialog';
import { Pager } from '../../shared/ui/pager';
import { TENANT_STATUS_CLASSES, TENANT_STATUS_LABELS } from './platform-labels';
import { openTenantCreate } from './tenant-create-dialog';

export const TENANTS_PAGE_SIZE = 20;

@Component({
  selector: 'app-tenant-list',
  imports: [RouterLink, Icon, Pager, EmptyState, LaPazPipe],
  template: `
    <div class="flex flex-col gap-5">
      <header class="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 class="text-[28px] font-bold tracking-tight">Centrales</h1>
          @if (page(); as result) {
            <p class="text-sm text-muted">
              {{ result.total === 1 ? '1 central' : result.total + ' centrales' }}
            </p>
          }
        </div>
        <button type="button" class="btn btn-primary" (click)="create()">
          <app-icon name="plus" [size]="18" />
          Nueva central
        </button>
      </header>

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
                placeholder="Nombre o identificador"
                [value]="search()"
                (input)="search.set($any($event.target).value)"
              />
            </span>
          </label>
        </div>

        @if (tenantsResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="tenantsResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (page(); as result) {
          @if (result.items.length === 0) {
            @if (search().trim() !== '') {
              <app-empty-state
                heading="Ninguna central coincide con la búsqueda"
                description="Pruebe con otro nombre o identificador."
              >
                <button type="button" class="btn btn-secondary" (click)="search.set('')">
                  Quitar búsqueda
                </button>
              </app-empty-state>
            } @else {
              <app-empty-state
                icon="building"
                heading="Aún no hay centrales"
                description="Cree la primera central con su administrador inicial."
              >
                <button type="button" class="btn btn-primary" (click)="create()">
                  <app-icon name="plus" [size]="18" />
                  Crear la primera central
                </button>
              </app-empty-state>
            }
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[640px]">
                <caption class="sr-only">
                  Centrales de la plataforma
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Nombre</th>
                    <th scope="col">Identificador</th>
                    <th scope="col">Estado</th>
                    <th scope="col">Alta</th>
                  </tr>
                </thead>
                <tbody>
                  @for (tenant of result.items; track tenant.id) {
                    <tr class="hover:bg-background">
                      <th scope="row" class="px-3 py-3 font-semibold">
                        <a
                          class="text-primary underline-offset-2 hover:underline"
                          [routerLink]="['/plataforma', tenant.id]"
                          >{{ tenant.name }}</a
                        >
                      </th>
                      <td class="font-mono">{{ tenant.slug }}</td>
                      <td>
                        <span class="chip" [class]="statusClasses[tenant.status]">{{
                          statusLabels[tenant.status]
                        }}</span>
                      </td>
                      <td>{{ tenant.createdAt | laPaz: 'date' }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de centrales"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando centrales…</p>
        }
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TenantList {
  private readonly tenantsService = inject(PlatformTenantsService);
  private readonly dialog = inject(Dialog);
  private readonly router = inject(Router);

  protected readonly statusLabels = TENANT_STATUS_LABELS;
  protected readonly statusClasses = TENANT_STATUS_CLASSES;
  protected readonly search = signal('');
  private readonly query = debouncedSearch(this.search);
  protected readonly pageNumber = linkedSignal({ source: this.query, computation: () => 1 });

  protected readonly tenantsResource = rxResource({
    params: () => ({
      q: this.query() || undefined,
      page: this.pageNumber(),
      pageSize: TENANTS_PAGE_SIZE,
    }),
    stream: ({ params }) => this.tenantsService.listTenants(params),
  });

  protected readonly page = computed(() =>
    this.tenantsResource.hasValue() ? this.tenantsResource.value() : undefined,
  );
  protected readonly errorMessage = computed(() => problemMessage(this.tenantsResource.error()));

  protected async create(): Promise<void> {
    const created = await openTenantCreate(this.dialog);
    if (!created) {
      return;
    }
    await showTemporaryPassword(this.dialog, {
      title: `Central ${created.tenant.name} creada`,
      fullName: created.admin.fullName,
      email: created.admin.email,
      password: created.adminTemporaryPassword,
    });
    await this.router.navigate(['/plataforma', created.tenant.id], {
      state: { notice: `Central ${created.tenant.name} creada.` },
    });
  }
}
