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
import { OwnersService } from '../../../api/services/owners.service';
import { canManageFleet } from '../../../core/auth/roles';
import { SessionStore } from '../../../core/auth/session.store';
import { problemMessage } from '../../../shared/forms/problem-details';
import { debouncedSearch } from '../../../shared/ui/debounced';
import { EmptyState } from '../../../shared/ui/empty-state';
import { Icon } from '../../../shared/ui/icon';
import { Pager } from '../../../shared/ui/pager';
import { PAGE_SIZE } from '../fleet-labels';
import { openOwnerForm } from './owner-form-dialog';

@Component({
  selector: 'app-owner-list',
  imports: [RouterLink, Icon, Pager, EmptyState],
  template: `
    <section class="flex flex-col gap-4" aria-labelledby="propietarios-titulo">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="propietarios-titulo" class="text-xl font-bold">Propietarios</h2>
          @if (page(); as result) {
            <p class="text-sm text-muted">
              {{ result.total === 1 ? '1 propietario' : result.total + ' propietarios' }}
            </p>
          }
        </div>
        @if (canManage()) {
          <button type="button" class="btn btn-primary" (click)="create()">
            <app-icon name="plus" [size]="18" />
            Registrar propietario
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
        </div>

        @if (ownersResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="ownersResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (page(); as result) {
          @if (result.items.length === 0) {
            @if (search().trim() !== '') {
              <app-empty-state
                heading="Ningún propietario coincide con la búsqueda"
                description="Pruebe con otro nombre o CI."
              >
                <button type="button" class="btn btn-secondary" (click)="search.set('')">
                  Quitar búsqueda
                </button>
              </app-empty-state>
            } @else {
              <app-empty-state
                icon="users"
                heading="Aún no hay propietarios registrados"
                [description]="
                  canManage()
                    ? 'Registre a los dueños de los buses para asignárselos al registrar cada bus.'
                    : 'El administrador de la central registra a los propietarios.'
                "
              >
                @if (canManage()) {
                  <button type="button" class="btn btn-primary" (click)="create()">
                    <app-icon name="plus" [size]="18" />
                    Registrar el primer propietario
                  </button>
                }
              </app-empty-state>
            }
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[560px]">
                <caption class="sr-only">
                  Propietarios de la central
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Nombre</th>
                    <th scope="col">CI</th>
                    <th scope="col">Teléfono</th>
                    <th scope="col">Buses</th>
                  </tr>
                </thead>
                <tbody>
                  @for (owner of result.items; track owner.id) {
                    <tr class="hover:bg-background">
                      <th scope="row" class="px-3 py-3 font-semibold">
                        <a
                          class="text-primary underline-offset-2 hover:underline"
                          [routerLink]="['/flota/propietarios', owner.id]"
                          >{{ owner.fullName }}</a
                        >
                      </th>
                      <td class="font-mono" [class.text-muted]="!owner.ci">
                        {{ owner.ci ?? '—' }}
                      </td>
                      <td [class.text-muted]="!owner.phone">{{ owner.phone ?? '—' }}</td>
                      <td>{{ owner.busCount }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de propietarios"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando propietarios…</p>
        }
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OwnerList {
  private readonly ownersService = inject(OwnersService);
  private readonly dialog = inject(Dialog);
  private readonly session = inject(SessionStore);

  protected readonly canManage = computed(() => canManageFleet(this.session.role()));
  protected readonly notice = signal<string | null>(
    (inject(Router).currentNavigation()?.extras.state?.['notice'] as string | undefined) ?? null,
  );
  protected readonly search = signal('');
  private readonly query = debouncedSearch(this.search);
  protected readonly pageNumber = linkedSignal({ source: this.query, computation: () => 1 });

  protected readonly ownersResource = rxResource({
    params: () => ({ q: this.query() || undefined, page: this.pageNumber(), pageSize: PAGE_SIZE }),
    stream: ({ params }) => this.ownersService.listOwners(params),
  });

  protected readonly page = computed(() =>
    this.ownersResource.hasValue() ? this.ownersResource.value() : undefined,
  );
  protected readonly errorMessage = computed(() => problemMessage(this.ownersResource.error()));

  protected async create(): Promise<void> {
    this.notice.set(null);
    const saved = await openOwnerForm(this.dialog, null);
    if (saved) {
      this.notice.set(`Propietario ${saved.fullName} registrado.`);
      this.ownersResource.reload();
    }
  }
}
