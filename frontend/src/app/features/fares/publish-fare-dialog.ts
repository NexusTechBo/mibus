import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { firstValueFrom, map, of, switchMap } from 'rxjs';
import { FareTableResponse } from '../../api/models/fare-table-response';
import { PublishFareTableResponse } from '../../api/models/publish-fare-table-response';
import { FaresService } from '../../api/services/fares.service';
import { formatLaPaz } from '../../shared/format/date-time';
import { isConcurrencyConflict, problemMessage } from '../../shared/forms/problem-details';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../shared/paging/all-pages';
import { dialogTitleId, whileDialogLocked } from '../../shared/ui/dialog';
import { generalChanges, generalChangeText, toDraftModel } from './fare-draft-model';
import { PASSENGER_DELAY_NOTICE } from './fare-labels';

export interface PublishFareData {
  table: FareTableResponse;
  reload: () => Promise<FareTableResponse>;
}

export const RELOADED_DRAFT_NOTICE =
  'Se cargó la versión actual del borrador. Revise la vigencia y los cambios, y vuelva a publicar.';

@Component({
  selector: 'app-publish-fare-dialog',
  template: `
    <div class="flex flex-col gap-4 p-5">
      <h2 class="text-lg font-bold" [id]="titleId">Publicar la versión {{ table().version }}</h2>

      <section class="flex flex-col gap-1">
        <h3 class="text-sm font-semibold text-label">Vigencia</h3>
        <p class="text-sm">{{ validity() }}</p>
      </section>

      @if (table().warnings.length > 0) {
        <div class="alert-warning flex flex-col gap-1">
          <p class="font-semibold">Advertencias</p>
          <ul class="list-disc pl-5">
            @for (warning of table().warnings; track warning.code + warning.message) {
              <li>{{ warning.message }}</li>
            }
          </ul>
        </div>
      }

      <section class="flex flex-col gap-1">
        <h3 class="text-sm font-semibold text-label">Cambios en la tarifa General</h3>
        @if (comparison.status() === 'error') {
          <p class="text-sm text-muted">
            No se pudo cargar la tarifa vigente para comparar. Puede publicar igual.
          </p>
        } @else if (comparison.hasValue()) {
          @if (current(); as current) {
            @if (changes().length === 0) {
              <p class="text-sm">
                Sin cambios frente a la vigente (versión {{ current.version }}).
              </p>
            } @else {
              <p class="text-[13px] text-muted">
                Frente a la vigente (versión {{ current.version }}):
              </p>
              <ul class="list-disc pl-5 text-sm">
                @for (change of changes(); track change.key) {
                  <li>{{ changeText(change) }}</li>
                }
              </ul>
            }
          } @else {
            <p class="text-sm">Es la primera tarifa publicada de la línea.</p>
          }
        } @else {
          <p class="text-sm text-muted" role="status">Comparando con la tarifa vigente…</p>
        }
      </section>

      @if (scheduled(); as scheduled) {
        <p class="alert-warning">
          La versión {{ scheduled.version }} ya está programada desde el
          {{ formatDate(scheduled.effectiveFrom) }}. Retírela en Tarifas antes de publicar otra.
        </p>
      }

      <ul class="list-disc pl-5 text-[13px] text-muted">
        <li>Lo publicado no se puede editar: para cambiarlo, cree una versión nueva.</li>
        <li>{{ delayNotice }}</li>
      </ul>

      <div aria-live="polite">
        @if (error(); as message) {
          <p class="alert-danger" role="alert">{{ message }}</p>
        } @else if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
      </div>

      <div class="flex flex-wrap justify-end gap-2">
        <button type="button" class="btn btn-secondary" [disabled]="busy()" (click)="ref.close()">
          Cancelar
        </button>
        <button type="button" class="btn btn-primary" [disabled]="busy()" (click)="publish()">
          {{ busy() ? 'Publicando…' : 'Publicar' }}
        </button>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PublishFareDialog {
  private readonly data = inject<PublishFareData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<PublishFareTableResponse>>(DialogRef);
  private readonly fares = inject(FaresService);
  protected readonly titleId = dialogTitleId();
  protected readonly delayNotice = PASSENGER_DELAY_NOTICE;
  protected readonly changeText = generalChangeText;
  protected readonly formatDate = formatLaPaz;

  protected readonly table = signal(this.data.table);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  protected readonly comparison = rxResource({
    params: () => this.data.table.lineId,
    stream: ({ params }) =>
      fetchAllPages((page) =>
        this.fares.listFareTables({ lineId: params, page, pageSize: MAX_PAGE_SIZE }),
      ).pipe(
        switchMap((versions) => {
          const current = versions.find((version) => version.state === 'Current');
          const scheduled = versions.find((version) => version.state === 'Scheduled') ?? null;
          return current
            ? this.fares
                .getFareTable({ id: current.id })
                .pipe(map((table) => ({ current: table, scheduled })))
            : of({ current: null, scheduled });
        }),
      ),
  });

  protected readonly current = computed(() =>
    this.comparison.hasValue() ? this.comparison.value().current : null,
  );
  protected readonly scheduled = computed(() =>
    this.comparison.hasValue() ? this.comparison.value().scheduled : null,
  );
  protected readonly changes = computed(() => {
    const current = this.current();
    return generalChanges(current ? toDraftModel(current) : null, toDraftModel(this.table()));
  });
  protected readonly validity = computed(() => {
    const from = this.table().effectiveFrom;
    return from
      ? `Rige desde el ${formatLaPaz(from)} (hora de La Paz).`
      : 'Rige en cuanto la publique.';
  });

  protected async publish(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      const table = this.table();
      const result = await whileDialogLocked(this.ref, () =>
        firstValueFrom(
          this.fares.publishFareTable({ id: table.id, body: { rowVersion: table.rowVersion } }),
        ),
      );
      this.ref.close(result);
    } catch (error) {
      this.error.set(problemMessage(error));
      if (isConcurrencyConflict(error)) {
        await this.reloadDraft();
      }
    } finally {
      this.busy.set(false);
    }
  }

  private async reloadDraft(): Promise<void> {
    try {
      this.table.set(await this.data.reload());
      this.error.set(null);
      this.notice.set(RELOADED_DRAFT_NOTICE);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
