import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  discountNotes,
  DraftModel,
  FARE_CATEGORIES,
  fareText,
  passengerRows,
} from './fare-draft-model';
import { CARD_HOLDERS_NOTICE, CATEGORY_LABELS, CATEGORY_SHORT_LABELS } from './fare-labels';

let nextPreviewId = 0;

@Component({
  selector: 'app-fare-passenger-preview',
  template: `
    <section class="card flex flex-col gap-3 p-5" [attr.aria-labelledby]="headingId">
      <h2 class="text-base font-bold" [id]="headingId">{{ heading() }}</h2>
      @if (description(); as text) {
        <p class="text-[13px] text-muted">{{ text }}</p>
      }
      @if (rows().length === 0) {
        <p class="text-sm text-muted">Aún no hay tramos.</p>
      } @else {
        <div class="overflow-x-auto">
          <table class="data-table">
            <caption class="sr-only">
              {{
                heading()
              }}
            </caption>
            <thead>
              <tr>
                <th scope="col">Tramo</th>
                @for (category of categories; track category) {
                  <th scope="col" class="text-right">
                    <span aria-hidden="true">{{ shortLabels[category] }}</span>
                    <span class="sr-only">{{ labels[category] }}</span>
                  </th>
                }
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.key) {
                <tr>
                  <th scope="row" class="font-medium">{{ row.label }}</th>
                  @for (category of categories; track category) {
                    <td
                      class="text-right font-semibold whitespace-nowrap"
                      [class.text-muted]="row.amounts[category] === null"
                    >
                      {{ fareText(row.amounts[category]) }}
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
      @for (note of notes(); track note) {
        <p class="text-[13px] text-muted">{{ note }}</p>
      }
      <p class="text-[13px] text-muted">{{ cardHolders }}</p>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FarePassengerPreview {
  readonly model = input.required<DraftModel>();
  readonly heading = input('Así lo ve el pasajero');
  readonly description = input<string | null>(null);

  protected readonly headingId = `vista-pasajero-${nextPreviewId++}`;
  protected readonly categories = FARE_CATEGORIES;
  protected readonly labels = CATEGORY_LABELS;
  protected readonly shortLabels = CATEGORY_SHORT_LABELS;
  protected readonly cardHolders = CARD_HOLDERS_NOTICE;
  protected readonly fareText = fareText;

  protected readonly rows = computed(() => passengerRows(this.model()));
  protected readonly notes = computed(() => discountNotes(this.model()));
}
