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
import { firstValueFrom } from 'rxjs';
import { LineResponse } from '../../../api/models/line-response';
import { LinesService } from '../../../api/services/lines.service';
import { LineSelectionStore } from '../../../core/lines/line-selection.store';
import { LaPazPipe } from '../../../shared/format/format.pipes';
import { RELOADED_RECORD_NOTICE } from '../../../shared/forms/concurrency';
import { problemMessage } from '../../../shared/forms/problem-details';
import { confirmAction } from '../../../shared/ui/confirm-dialog';
import { debouncedSearch } from '../../../shared/ui/debounced';
import { EmptyState } from '../../../shared/ui/empty-state';
import { Icon } from '../../../shared/ui/icon';
import { Pager } from '../../../shared/ui/pager';
import { openLineForm } from './line-form-dialog';

type ActiveFilter = 'active' | 'inactive' | 'all';

export const LINES_PAGE_SIZE = 20;

@Component({
  selector: 'app-line-list',
  imports: [Icon, Pager, EmptyState, LaPazPipe],
  template: `
    <section class="flex flex-col gap-4" aria-labelledby="lineas-titulo">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="lineas-titulo" class="text-xl font-bold">Líneas</h2>
          @if (page(); as result) {
            <p class="text-sm text-muted">
              {{ result.total === 1 ? '1 línea' : result.total + ' líneas' }}
            </p>
          }
        </div>
        <button type="button" class="btn btn-primary" (click)="create()">
          <app-icon name="plus" [size]="18" />
          Registrar línea
        </button>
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
                placeholder="Código o nombre"
                [value]="search()"
                (input)="search.set($any($event.target).value)"
              />
            </span>
          </label>
          <label class="flex flex-col gap-1.5">
            <span class="field-label">Estado</span>
            <select class="field-input" (change)="activeFilter.set($any($event.target).value)">
              @for (option of filterOptions; track option.value) {
                <option [value]="option.value" [selected]="option.value === activeFilter()">
                  {{ option.label }}
                </option>
              }
            </select>
          </label>
        </div>

        @if (linesResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="linesResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (page(); as result) {
          @if (result.items.length === 0) {
            @if (hasFilters()) {
              <app-empty-state
                heading="Ninguna línea coincide con los filtros"
                description="Pruebe con otro código o nombre, o quite los filtros."
              >
                <button type="button" class="btn btn-secondary" (click)="clearFilters()">
                  Quitar filtros
                </button>
              </app-empty-state>
            } @else {
              <app-empty-state
                icon="route"
                heading="La central aún no tiene líneas"
                description="Registre la primera línea: después podrá publicar sus rutas, cargar tarifas y registrar sus buses."
              >
                <button type="button" class="btn btn-primary" (click)="create()">
                  <app-icon name="plus" [size]="18" />
                  Registrar la primera línea
                </button>
              </app-empty-state>
            }
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[640px]">
                <caption class="sr-only">
                  Líneas de la central
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Código</th>
                    <th scope="col">Nombre</th>
                    <th scope="col">Estado</th>
                    <th scope="col">Última modificación</th>
                    <th scope="col"><span class="sr-only">Acciones</span></th>
                  </tr>
                </thead>
                <tbody>
                  @for (line of result.items; track line.id) {
                    <tr class="hover:bg-background" [attr.data-line]="line.code">
                      <th scope="row" class="px-3 py-3 font-semibold">
                        <span class="flex items-center gap-2">
                          <span
                            class="size-4 shrink-0 rounded-full border border-border"
                            [style.background-color]="line.color"
                            aria-hidden="true"
                          ></span>
                          {{ line.code }}
                        </span>
                      </th>
                      <td>{{ line.name }}</td>
                      <td>
                        <span
                          class="chip"
                          [class]="
                            line.active
                              ? 'bg-occupancy-empty-bg text-occupancy-empty'
                              : 'bg-divider text-label'
                          "
                          >{{ line.active ? 'Activa' : 'Inactiva' }}</span
                        >
                      </td>
                      <td>{{ line.updatedAt | laPaz }}</td>
                      <td>
                        <span class="flex flex-wrap justify-end gap-2">
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [attr.aria-label]="'Editar la línea ' + line.code"
                            (click)="edit(line)"
                          >
                            Editar
                          </button>
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [attr.aria-label]="
                              (line.active ? 'Desactivar la línea ' : 'Activar la línea ') +
                              line.code
                            "
                            (click)="toggleActive(line)"
                          >
                            {{ line.active ? 'Desactivar' : 'Activar' }}
                          </button>
                        </span>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de líneas"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando líneas…</p>
        }
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineList {
  private readonly linesService = inject(LinesService);
  private readonly selection = inject(LineSelectionStore);
  private readonly dialog = inject(Dialog);

  protected readonly filterOptions: { value: ActiveFilter; label: string }[] = [
    { value: 'all', label: 'Todas' },
    { value: 'active', label: 'Activas' },
    { value: 'inactive', label: 'Inactivas' },
  ];

  protected readonly notice = signal<string | null>(null);
  protected readonly search = signal('');
  private readonly query = debouncedSearch(this.search);
  protected readonly activeFilter = signal<ActiveFilter>('all');

  private readonly filters = computed(() => ({
    q: this.query() || undefined,
    active: this.activeFilter() === 'all' ? undefined : this.activeFilter() === 'active',
  }));
  protected readonly pageNumber = linkedSignal({ source: this.filters, computation: () => 1 });

  protected readonly linesResource = rxResource({
    params: () => ({ ...this.filters(), page: this.pageNumber(), pageSize: LINES_PAGE_SIZE }),
    stream: ({ params }) => this.linesService.listLines(params),
  });

  protected readonly page = computed(() =>
    this.linesResource.hasValue() ? this.linesResource.value() : undefined,
  );
  protected readonly errorMessage = computed(() => problemMessage(this.linesResource.error()));
  protected readonly hasFilters = computed(
    () => this.search().trim() !== '' || this.activeFilter() !== 'all',
  );

  protected clearFilters(): void {
    this.search.set('');
    this.activeFilter.set('all');
  }

  private afterChange(message: string): void {
    this.linesResource.reload();
    this.selection.reload();
    this.notice.set(message);
  }

  protected async create(): Promise<void> {
    this.notice.set(null);
    const saved = await openLineForm(this.dialog, null);
    if (saved) {
      this.afterChange(`Línea ${saved.code} registrada.`);
    }
  }

  protected async edit(line: LineResponse): Promise<void> {
    this.notice.set(null);
    const saved = await openLineForm(this.dialog, line);
    if (saved) {
      this.afterChange(`Cambios de la línea ${saved.code} guardados.`);
    }
  }

  protected async toggleActive(line: LineResponse): Promise<void> {
    this.notice.set(null);
    const activate = !line.active;
    const confirmed = await confirmAction(this.dialog, {
      title: activate ? `¿Activar la línea ${line.code}?` : `¿Desactivar la línea ${line.code}?`,
      message: activate
        ? 'Volverá a aparecer en el panel y en la app del pasajero, y se podrán abrir turnos en ella.'
        : 'Dejará de aparecer en el selector del panel y en la app del pasajero, y no se podrán abrir turnos en ella. Sus buses, rutas y tarifas se conservan. No se puede desactivar mientras tenga turnos activos.',
      confirmLabel: activate ? 'Activar' : 'Desactivar',
      busyLabel: 'Guardando…',
      tone: activate ? 'primary' : 'danger',
      reload: () => {
        this.linesResource.reload();
        this.notice.set(RELOADED_RECORD_NOTICE);
      },
      action: () =>
        firstValueFrom(
          this.linesService.updateLine({
            id: line.id,
            body: {
              code: line.code,
              name: line.name,
              color: line.color,
              active: activate,
              version: line.version,
            },
          }),
        ),
    });
    if (confirmed) {
      this.afterChange(
        activate ? `Línea ${line.code} activada.` : `Línea ${line.code} desactivada.`,
      );
    }
  }
}
