import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { RouteResponse } from '../../../api/models/route-response';
import { formatKm } from '../../../shared/format/distance';
import { ROUTES_PATH } from './route-drafts';
import {
  DIRECTION_NAMES,
  landmarkCountLabel,
  publishedLabel,
  ROUTE_STATUS_LABELS,
} from './route-labels';

export const SMALL_SCREEN_ROUTE_NOTICE = 'Para editar el recorrido use una computadora.';

@Component({
  selector: 'app-route-read-only',
  imports: [RouterLink],
  template: `
    <div class="flex flex-col gap-4 p-4">
      <h2 class="text-lg font-bold">
        {{ statusLabel() }} · versión {{ route().version }} de la {{ directionName() }}
      </h2>
      @if (route().status === 'Draft') {
        <p class="alert-info" role="status">{{ smallScreenNotice }}</p>
      }
      <dl class="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
        <dt class="text-muted">Largo</dt>
        <dd data-testid="route-length">{{ km(route().lengthM) }}</dd>
        <dt class="text-muted">Puntos</dt>
        <dd>{{ landmarkCount(route().landmarks.length) }}</dd>
        <dt class="text-muted">Publicación</dt>
        <dd>{{ publication() }}</dd>
      </dl>

      @if (route().warnings.length > 0) {
        <div class="alert-warning flex flex-col gap-1" role="status">
          <p class="font-semibold">Advertencias</p>
          <ul class="list-disc pl-5">
            @for (warning of route().warnings; track warning.code + warning.message) {
              <li>{{ warning.message }}</li>
            }
          </ul>
        </div>
      }

      <section class="flex flex-col gap-2" aria-labelledby="puntos-solo-lectura">
        <h3 id="puntos-solo-lectura" class="field-label">Puntos de referencia</h3>
        @if (route().landmarks.length === 0) {
          <p class="text-sm text-muted">Este recorrido no tiene puntos de referencia.</p>
        } @else {
          <ol class="flex flex-col gap-1 text-sm" data-testid="landmarks">
            @for (landmark of route().landmarks; track landmark.id) {
              <li class="flex justify-between gap-2 border-t border-divider pt-1 first:border-t-0">
                <span>{{ $index + 1 }}. {{ landmark.name }}</span>
                <span class="shrink-0 text-muted">{{ km(landmark.progressM) }}</span>
              </li>
            }
          </ol>
        }
      </section>

      @if (route().status === 'Published') {
        <div class="flex flex-wrap gap-2">
          @if (draftId(); as id) {
            <a class="btn btn-primary btn-sm" [routerLink]="[routesPath, id]">Ir al borrador</a>
          } @else if (canCreateDraft()) {
            <button
              type="button"
              class="btn btn-primary btn-sm"
              [disabled]="creating()"
              (click)="createDraft.emit()"
            >
              {{ creating() ? 'Creando…' : 'Nueva versión' }}
            </button>
          }
        </div>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RouteReadOnly {
  readonly route = input.required<RouteResponse>();
  readonly draftId = input<string | null>(null);
  readonly canCreateDraft = input(false);
  readonly creating = input(false);
  readonly createDraft = output<void>();

  protected readonly routesPath = ROUTES_PATH;
  protected readonly smallScreenNotice = SMALL_SCREEN_ROUTE_NOTICE;
  protected readonly km = formatKm;
  protected readonly landmarkCount = landmarkCountLabel;
  protected readonly directionName = computed(() => DIRECTION_NAMES[this.route().direction]);
  protected readonly statusLabel = computed(() => ROUTE_STATUS_LABELS[this.route().status]);
  protected readonly publication = computed(() =>
    publishedLabel(this.route().publishedAt, this.route().publishedByName),
  );
}
