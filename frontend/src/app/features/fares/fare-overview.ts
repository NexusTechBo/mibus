import { Dialog } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { FareTableState } from '../../api/models/fare-table-state';
import { FareTableSummaryResponse } from '../../api/models/fare-table-summary-response';
import { FaresService } from '../../api/services/fares.service';
import { ZonesService } from '../../api/services/zones.service';
import { SessionStore } from '../../core/auth/session.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { formatLaPaz } from '../../shared/format/date-time';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { problemMessage } from '../../shared/forms/problem-details';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../shared/paging/all-pages';
import { confirmAction } from '../../shared/ui/confirm-dialog';
import { dialogResult, openPanelDialog } from '../../shared/ui/dialog';
import { EmptyState } from '../../shared/ui/empty-state';
import { Icon } from '../../shared/ui/icon';
import {
  FARE_STATE_CLASSES,
  FARE_STATE_LABELS,
  segmentCountLabel,
  validityLabel,
} from './fare-labels';
import {
  NewFareVersionData,
  NewFareVersionDialog,
  NewFareVersionResult,
} from './new-fare-version-dialog';

interface FareCard {
  state: FareTableState;
  title: string;
  table: FareTableSummaryResponse | undefined;
  empty: string;
}

export const DRAFT_EXISTS_MESSAGE =
  'Ya existe un borrador de tarifas para esta línea. Actualice la página para continuarlo.';

@Component({
  selector: 'app-fare-overview',
  imports: [RouterLink, Icon, EmptyState, LaPazPipe],
  template: `
    <div class="flex flex-col gap-5">
      <header class="flex flex-wrap items-end justify-between gap-3">
        <div class="flex min-w-0 flex-col gap-1">
          <h1 class="text-[28px] font-bold tracking-tight">Tarifas</h1>
          <p class="text-sm text-muted">
            @if (line(); as current) {
              Línea {{ current.code }} · {{ current.name }}.
            }
            La tarifa depende del tramo (zona de origen y destino) y de la categoría del pasajero.
          </p>
        </div>
        @if (isAdmin() && versions()) {
          @if (draft(); as draft) {
            <a class="btn btn-primary" [routerLink]="['/tarifas', draft.id]">Continuar borrador</a>
          } @else {
            <button type="button" class="btn btn-primary" (click)="createVersion()">
              <app-icon name="plus" [size]="18" />
              Nueva versión
            </button>
          }
        }
      </header>

      @if (lines.hasError()) {
        <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
          <span class="grow">No se pudieron cargar las líneas de la central.</span>
          <button type="button" class="btn btn-secondary" (click)="lines.reload()">
            Reintentar
          </button>
        </div>
      } @else if (!lines.isLoading() && lines.lines().length === 0) {
        <section class="card">
          @if (isAdmin()) {
            <app-empty-state
              icon="ticket"
              heading="La central aún no tiene líneas"
              description="Registre una línea y sus zonas tarifarias: después podrá cargar sus tarifas aquí."
            >
              <a class="btn btn-primary" routerLink="/configuracion/primeros-pasos"
                >Ir a primeros pasos</a
              >
            </app-empty-state>
          } @else {
            <app-empty-state
              icon="ticket"
              heading="La central aún no tiene líneas"
              description="El administrador de la central registra las líneas y sus tarifas."
            />
          }
        </section>
      } @else if (!lines.isLoading() && !lineId()) {
        <section class="card flex flex-col gap-2 p-5">
          <h2 class="text-lg font-bold">Elija una línea</h2>
          <p class="text-sm text-muted">
            Elija una línea en el selector de arriba para ver sus tarifas.
          </p>
        </section>
      } @else {
        <div class="flex flex-col gap-2" aria-live="polite">
          @if (notice(); as message) {
            <p class="alert-info" role="status">{{ message }}</p>
          }
          @if (error(); as message) {
            <p class="alert-danger" role="alert">{{ message }}</p>
          }
        </div>

        @if (noZones()) {
          <p class="alert-warning">
            Primero cree las zonas tarifarias en
            <a routerLink="/rutas/zonas" class="font-semibold underline">Rutas y zonas</a>.
          </p>
        }

        @if (versionsResource.status() === 'error') {
          <div class="alert-danger flex flex-wrap items-center gap-3" role="alert">
            <span class="grow">{{ loadError() }}</span>
            <button type="button" class="btn btn-secondary" (click)="versionsResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (versions(); as list) {
          @if (isAdmin() && scheduled(); as scheduled) {
            <p class="alert-info">
              La versión {{ scheduled.version }} está programada para regir desde el
              {{ scheduled.effectiveFrom | laPaz }}. Para publicar otra versión, primero retírela.
            </p>
          }

          <div class="flex flex-wrap gap-4">
            @for (card of cards(); track card.state) {
              <article
                class="card flex min-w-0 flex-1 basis-64 flex-col gap-1 p-4"
                [attr.aria-labelledby]="'tarjeta-' + card.state"
              >
                <h2 class="text-base font-bold" [id]="'tarjeta-' + card.state">
                  {{ card.title }}
                </h2>
                @if (card.table; as table) {
                  <p class="text-sm font-semibold">Versión {{ table.version }}</p>
                  <p class="text-sm text-muted">
                    {{ validity(table) }}
                  </p>
                  <p class="text-sm text-muted">{{ segmentCount(table.segmentCount) }}</p>
                  <div class="mt-1 flex flex-wrap gap-2">
                    @if (card.state === 'Draft' && isAdmin()) {
                      <a class="btn btn-primary btn-sm" [routerLink]="['/tarifas', table.id]"
                        >Continuar borrador</a
                      >
                    } @else {
                      <a
                        class="btn btn-secondary btn-sm"
                        [routerLink]="['/tarifas', table.id]"
                        [attr.aria-label]="'Ver la versión ' + table.version"
                        >Ver</a
                      >
                    }
                    @if (card.state === 'Scheduled' && isAdmin()) {
                      <button
                        type="button"
                        class="btn btn-secondary btn-sm"
                        (click)="retire(table)"
                      >
                        Retirar programada
                      </button>
                    }
                  </div>
                } @else {
                  <p class="text-sm text-muted">{{ card.empty }}</p>
                }
              </article>
            }
          </div>

          <section class="card flex flex-col" aria-labelledby="historial-titulo">
            <h2 id="historial-titulo" class="border-b border-divider p-4 text-base font-bold">
              Historial
            </h2>
            @if (list.length === 0) {
              <app-empty-state
                icon="ticket"
                [heading]="emptyHeading()"
                [description]="
                  isAdmin()
                    ? 'Cree la primera versión: un borrador que puede revisar antes de publicarlo.'
                    : 'El administrador de la central carga y publica las tarifas.'
                "
              />
            } @else {
              <div class="overflow-x-auto">
                <table class="data-table min-w-[720px]">
                  <caption class="sr-only">
                    Versiones de la tarifa
                  </caption>
                  <thead>
                    <tr>
                      <th scope="col">Versión</th>
                      <th scope="col">Estado</th>
                      <th scope="col">Vigencia</th>
                      <th scope="col">Tramos</th>
                      <th scope="col">Publicación</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (version of list; track version.id) {
                      <tr class="hover:bg-background">
                        <th scope="row" class="font-semibold">
                          <a
                            class="text-primary underline-offset-2 hover:underline"
                            [routerLink]="['/tarifas', version.id]"
                            [attr.aria-label]="'Versión ' + version.version + ', ver detalle'"
                            >v{{ version.version }}</a
                          >
                        </th>
                        <td>
                          <span class="chip" [class]="stateClasses[version.state]">{{
                            stateLabels[version.state]
                          }}</span>
                        </td>
                        <td>{{ validity(version) }}</td>
                        <td>{{ version.segmentCount }}</td>
                        <td [class.text-muted]="!version.publishedAt">
                          @if (version.publishedAt) {
                            Publicada el {{ version.publishedAt | laPaz }}
                            @if (version.publishedByName; as name) {
                              por {{ name }}
                            }
                          } @else {
                            —
                          }
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          </section>
        } @else {
          <p class="text-sm text-muted" role="status">Cargando tarifas…</p>
        }
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FareOverview {
  private readonly fares = inject(FaresService);
  private readonly zones = inject(ZonesService);
  private readonly dialog = inject(Dialog);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);
  protected readonly lines = inject(LineSelectionStore);

  protected readonly stateLabels = FARE_STATE_LABELS;
  protected readonly stateClasses = FARE_STATE_CLASSES;
  protected readonly segmentCount = segmentCountLabel;

  protected readonly isAdmin = computed(() => this.session.role() === 'TenantAdmin');
  protected readonly lineId = computed(() => this.lines.selectedLineId());
  protected readonly line = computed(() => this.lines.selectedLine());
  protected readonly notice = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);

  protected readonly versionsResource = rxResource({
    params: () => this.lineId() ?? undefined,
    stream: ({ params }) => this.fetchVersions(params),
  });

  private readonly zonesResource = rxResource({
    params: () => (this.isAdmin() ? true : undefined),
    stream: () => this.zones.listZones({ status: 'Active', page: 1, pageSize: 1 }),
  });

  protected readonly noZones = computed(
    () => this.zonesResource.hasValue() && this.zonesResource.value().total === 0,
  );
  protected readonly versions = computed(() =>
    this.versionsResource.hasValue() ? this.versionsResource.value() : undefined,
  );
  protected readonly loadError = computed(() => problemMessage(this.versionsResource.error()));
  private readonly byState = (state: FareTableState) =>
    this.versions()?.find((version) => version.state === state);
  protected readonly current = computed(() => this.byState('Current'));
  protected readonly scheduled = computed(() => this.byState('Scheduled'));
  protected readonly draft = computed(() => this.byState('Draft'));

  protected readonly cards = computed<FareCard[]>(() => [
    {
      state: 'Current',
      title: 'Vigente',
      table: this.current(),
      empty: 'La línea aún no tiene tarifa vigente: el pasajero no ve montos.',
    },
    {
      state: 'Scheduled',
      title: 'Programada',
      table: this.scheduled(),
      empty: 'No hay ninguna tarifa programada.',
    },
    {
      state: 'Draft',
      title: 'Borrador',
      table: this.draft(),
      empty: this.isAdmin()
        ? 'No hay borrador. Cree una versión nueva para cambiar las tarifas.'
        : 'No hay borrador.',
    },
  ]);

  protected readonly emptyHeading = computed(() => {
    const code = this.line()?.code;
    return code ? `Aún no hay tarifas en la línea ${code}` : 'Aún no hay tarifas';
  });

  protected validity(version: FareTableSummaryResponse): string {
    return validityLabel(version.effectiveFrom, version.effectiveUntil);
  }

  private fetchVersions(lineId: string) {
    return fetchAllPages((page) =>
      this.fares.listFareTables({ lineId, page, pageSize: MAX_PAGE_SIZE }),
    );
  }

  protected async createVersion(): Promise<void> {
    const line = this.line();
    const versions = this.versions();
    if (!line || !versions) {
      return;
    }
    this.notice.set(null);
    this.error.set(null);
    const result = await dialogResult(
      openPanelDialog<NewFareVersionResult, NewFareVersionData, NewFareVersionDialog>(
        this.dialog,
        NewFareVersionDialog,
        { lineId: line.id, lineCode: line.code, versions },
      ),
    );
    if (!result) {
      return;
    }
    if (result.kind === 'created') {
      await this.router.navigate(['/tarifas', result.table.id]);
      return;
    }
    await this.openExistingDraft(line.id);
  }

  private async openExistingDraft(lineId: string): Promise<void> {
    try {
      const latest = await firstValueFrom(this.fetchVersions(lineId));
      const draft = latest.find((version) => version.state === 'Draft');
      if (draft) {
        await this.router.navigate(['/tarifas', draft.id]);
        return;
      }
      this.versionsResource.set(latest);
      this.error.set(DRAFT_EXISTS_MESSAGE);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  protected async retire(table: FareTableSummaryResponse): Promise<void> {
    this.notice.set(null);
    this.error.set(null);
    const from = formatLaPaz(table.effectiveFrom);
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Retirar la versión ${table.version} programada?`,
      message: `Ya no regirá desde el ${from}: el pasajero deja de ver «Desde el ${from}: nuevas tarifas.» y sigue rigiendo la tarifa vigente. La versión queda en el historial como retirada.`,
      confirmLabel: 'Retirar programada',
      busyLabel: 'Retirando…',
      tone: 'danger',
      action: () => firstValueFrom(this.fares.archiveFareTable({ id: table.id })),
    });
    if (confirmed) {
      this.notice.set(`Versión ${table.version} retirada.`);
      this.versionsResource.reload();
    }
  }
}
