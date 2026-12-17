import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { PublishFareTableResponse } from '../../api/models/publish-fare-table-response';
import { FaresService } from '../../api/services/fares.service';
import { SessionStore } from '../../core/auth/session.store';
import { formatLaPaz } from '../../shared/format/date-time';
import { PendingChanges } from '../../shared/forms/pending-changes.guard';
import { isProblem, problemMessage } from '../../shared/forms/problem-details';
import { Icon } from '../../shared/ui/icon';
import { FareDraftEditor } from './fare-draft-editor';
import { FARE_STATE_CLASSES, FARE_STATE_LABELS, PASSENGER_DELAY_NOTICE } from './fare-labels';
import { FareTableView } from './fare-table-view';

export function publishedNotice(response: PublishFareTableResponse): string {
  const table = response.fareTable;
  return table.state === 'Scheduled' && table.effectiveFrom
    ? `Versión ${table.version} publicada: rige desde el ${formatLaPaz(table.effectiveFrom)}. ${PASSENGER_DELAY_NOTICE}`
    : `Versión ${table.version} publicada: ya está vigente. ${PASSENGER_DELAY_NOTICE}`;
}

@Component({
  selector: 'app-fare-table-page',
  imports: [RouterLink, Icon, FareDraftEditor, FareTableView],
  template: `
    <div class="flex flex-col gap-4">
      <a routerLink="/tarifas" class="btn-link self-start">
        <app-icon name="chevronLeft" [size]="16" />
        Volver a tarifas
      </a>

      @if (tableResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-5" role="alert">
          @if (notFound()) {
            <h1 class="text-lg font-bold">No encontramos esta tarifa</h1>
            <p class="text-sm text-muted">No existe, se eliminó o pertenece a otra central.</p>
          } @else {
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="tableResource.reload()">
              Reintentar
            </button>
          }
        </div>
      } @else if (table(); as table) {
        <header class="flex flex-col gap-1">
          <h1 class="text-[28px] font-bold tracking-tight">Tarifas · Línea {{ table.lineCode }}</h1>
          <p class="flex flex-wrap items-center gap-2 text-sm text-muted">
            Versión {{ table.version }}
            <span class="chip" [class]="stateClasses[table.state]">{{
              stateLabels[table.state]
            }}</span>
          </p>
        </header>

        <div aria-live="polite">
          @if (notice(); as message) {
            <p class="alert-info" role="status">{{ message }}</p>
          }
        </div>

        @if (table.state === 'Draft' && canEdit()) {
          <app-fare-draft-editor
            [table]="table"
            (published)="onPublished($event)"
            (deleted)="onDeleted()"
            (reloadRequested)="tableResource.reload()"
          />
        } @else {
          <app-fare-table-view [table]="table" />
        }
      } @else {
        <p class="text-sm text-muted" role="status">Cargando tarifa…</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FareTablePage implements PendingChanges {
  private readonly fares = inject(FaresService);
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);
  private readonly editor = viewChild(FareDraftEditor);

  readonly id = input.required<string>();

  protected readonly stateLabels = FARE_STATE_LABELS;
  protected readonly stateClasses = FARE_STATE_CLASSES;
  protected readonly canEdit = computed(() => this.session.role() === 'TenantAdmin');
  protected readonly notice = signal<string | null>(null);

  protected readonly tableResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.fares.getFareTable({ id: params }),
  });

  protected readonly table = computed(() =>
    this.tableResource.hasValue() ? this.tableResource.value() : undefined,
  );
  protected readonly notFound = computed(() => isProblem(this.tableResource.error(), 404));
  protected readonly errorMessage = computed(() => problemMessage(this.tableResource.error()));

  hasPendingChanges(): boolean {
    return this.editor()?.hasPendingChanges() ?? false;
  }

  protected onPublished(response: PublishFareTableResponse): void {
    this.tableResource.set(response.fareTable);
    this.notice.set(publishedNotice(response));
  }

  protected onDeleted(): void {
    void this.router.navigate(['/tarifas']);
  }
}
