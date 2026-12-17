import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { PublishRouteResponse } from '../../../api/models/publish-route-response';
import { RouteResponse } from '../../../api/models/route-response';
import { RoutesService } from '../../../api/services/routes.service';
import { formatKm } from '../../../shared/format/distance';
import {
  isConcurrencyConflict,
  isProblem,
  problemMessage,
} from '../../../shared/forms/problem-details';
import { dialogTitleId, whileDialogLocked } from '../../../shared/ui/dialog';
import { DIRECTION_NAMES, landmarkCountLabel, ROUTE_PASSENGER_NOTICE } from './route-labels';

export interface PublishRouteData {
  route: RouteResponse;
  previousVersion: number | null;
  reload: () => Promise<RouteResponse>;
  onGone: (message: string) => void;
}

export const RELOADED_ROUTE_NOTICE =
  'Se cargó la versión actual del borrador. Revise el recorrido y las advertencias, y vuelva a publicar.';

@Component({
  selector: 'app-publish-route-dialog',
  template: `
    <div class="flex flex-col gap-4 p-5">
      <h2 class="text-lg font-bold" [id]="titleId">
        Publicar la versión {{ route().version }} de la {{ directionName() }}
      </h2>

      <p class="text-sm">
        {{ km(route().lengthM) }} · {{ landmarkCount(route().landmarks.length) }}
      </p>

      @if (route().warnings.length > 0) {
        <div class="alert-warning flex flex-col gap-1">
          <p class="font-semibold">Advertencias</p>
          <ul class="list-disc pl-5">
            @for (warning of route().warnings; track warning.code + warning.message) {
              <li>{{ warning.message }}</li>
            }
          </ul>
        </div>
      }

      <ul class="list-disc pl-5 text-[13px] text-muted">
        @if (data.previousVersion; as previous) {
          <li>La versión {{ previous }} publicada pasa a archivada.</li>
        } @else {
          <li>Es el primer recorrido publicado de la {{ directionName() }}.</li>
        }
        <li>Lo publicado no se puede editar: para cambiarlo, cree una versión nueva.</li>
        <li>{{ passengerNotice }}</li>
        <li>
          Si el recorrido cambió de calles, revise en Tarifas las advertencias de zonas (por
          ejemplo, una zona que la ruta ya no cruza).
        </li>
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
export class PublishRouteDialog {
  protected readonly data = inject<PublishRouteData>(DIALOG_DATA);
  protected readonly ref = inject<DialogRef<PublishRouteResponse>>(DialogRef);
  private readonly routes = inject(RoutesService);
  protected readonly titleId = dialogTitleId();
  protected readonly passengerNotice = ROUTE_PASSENGER_NOTICE;
  protected readonly km = formatKm;
  protected readonly landmarkCount = landmarkCountLabel;

  protected readonly route = signal(this.data.route);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly directionName = computed(() => DIRECTION_NAMES[this.route().direction]);

  protected async publish(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      const route = this.route();
      const result = await whileDialogLocked(this.ref, () =>
        firstValueFrom(
          this.routes.publishRoute({ id: route.id, body: { rowVersion: route.rowVersion } }),
        ),
      );
      this.ref.close(result);
    } catch (error) {
      if (isProblem(error, 409, 'conflict') || isProblem(error, 404)) {
        this.data.onGone(problemMessage(error));
        this.ref.close();
        return;
      }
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
      this.route.set(await this.data.reload());
      this.error.set(null);
      this.notice.set(RELOADED_ROUTE_NOTICE);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
