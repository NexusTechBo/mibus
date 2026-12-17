import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { FareTableResponse } from '../../api/models/fare-table-response';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { DISCOUNTABLE_CATEGORIES, toDraftModel } from './fare-draft-model';
import { CATEGORY_LABELS, segmentCountLabel, validityLabel } from './fare-labels';
import { FarePassengerPreview } from './fare-passenger-preview';

@Component({
  selector: 'app-fare-table-view',
  imports: [FarePassengerPreview, LaPazPipe],
  template: `
    <div class="flex flex-wrap items-start gap-4">
      <section
        class="card flex min-w-0 grow basis-[320px] flex-col gap-4 p-5"
        aria-labelledby="resumen-tarifa"
      >
        <h2 id="resumen-tarifa" class="text-base font-bold">Resumen</h2>
        <dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-[auto_1fr]">
          <dt class="text-muted">Vigencia</dt>
          <dd>{{ validity() }}</dd>
          <dt class="text-muted">Tramos</dt>
          <dd>{{ segments() }}</dd>
          @for (item of categorySummary(); track item.label) {
            <dt class="text-muted">{{ item.label }}</dt>
            <dd>{{ item.text }}</dd>
          }
          <dt class="text-muted">Publicación</dt>
          <dd>
            @if (table().publishedAt) {
              Publicada el {{ table().publishedAt | laPaz }}
              @if (table().publishedByName; as name) {
                por {{ name }}
              }
            } @else {
              <span class="text-muted">Sin publicar</span>
            }
          </dd>
        </dl>
        @if (table().state === 'Draft') {
          <p class="alert-info">Este borrador lo edita y publica el administrador de la central.</p>
        }
        @if (table().state === 'Archived') {
          <p class="alert-info">Esta versión fue retirada antes de regir: no se aplicó nunca.</p>
        }
        @if (table().warnings.length > 0) {
          <div class="alert-warning flex flex-col gap-1" role="status">
            <p class="font-semibold">Advertencias</p>
            <ul class="list-disc pl-5">
              @for (warning of table().warnings; track warning.code + warning.message) {
                <li>{{ warning.message }}</li>
              }
            </ul>
          </div>
        }
      </section>
      <app-fare-passenger-preview
        class="min-w-0 grow-[2] basis-[520px]"
        [model]="model()"
        heading="Tarifas por tramo"
        description="Así la ve el pasajero en la app."
      />
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FareTableView {
  readonly table = input.required<FareTableResponse>();

  protected readonly model = computed(() => toDraftModel(this.table()));
  protected readonly validity = computed(() =>
    validityLabel(this.table().effectiveFrom, this.table().effectiveUntil),
  );
  protected readonly segments = computed(() => segmentCountLabel(this.model().segments.length));
  protected readonly categorySummary = computed(() =>
    DISCOUNTABLE_CATEGORIES.map((category) => {
      const setting = this.model().categories[category];
      return {
        label: CATEGORY_LABELS[category],
        text:
          setting.calculation === 'DiscountPercent'
            ? `${setting.discountPercent ?? '—'} % de descuento sobre la General`
            : 'Monto fijo por tramo',
      };
    }),
  );
}
