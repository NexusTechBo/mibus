import { Dialog } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { ShiftDetailResponse } from '../../api/models/shift-detail-response';
import { ShiftTripResponse } from '../../api/models/shift-trip-response';
import { ShiftsService } from '../../api/services/shifts.service';
import { canOperateShifts } from '../../core/auth/roles';
import { SessionStore } from '../../core/auth/session.store';
import { formatDuration } from '../../shared/format/date-time';
import { DIRECTION_LABELS } from '../../shared/format/direction';
import { formatKm } from '../../shared/format/distance';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { isProblem, problemMessage } from '../../shared/forms/problem-details';
import { Icon } from '../../shared/ui/icon';
import { openForceClose } from './force-close-dialog';
import { SHIFT_STATUS_CLASSES, SHIFT_STATUS_LABELS } from './shift-labels';
import { ShiftTrackMap } from './shift-track-map';

interface TripRow {
  trip: ShiftTripResponse;
  direction: string;
  duration: string;
  distance: string;
}

@Component({
  selector: 'app-shift-detail',
  imports: [RouterLink, Icon, LaPazPipe, ShiftTrackMap],
  template: `
    <div class="flex flex-col gap-4">
      <a routerLink="/turnos" class="btn-link self-start">
        <app-icon name="chevronLeft" [size]="16" />
        Volver a turnos
      </a>

      @if (shiftResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-5" role="alert">
          @if (notFound()) {
            <h2 class="text-lg font-bold">No encontramos este turno</h2>
            <p class="text-sm text-muted">No existe o pertenece a otra central.</p>
          } @else {
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="shiftResource.reload()">
              Reintentar
            </button>
          }
        </div>
      } @else if (shift(); as shift) {
        <section class="card flex flex-col gap-5 p-5" aria-labelledby="turno-titulo">
          <div class="flex flex-wrap items-start justify-between gap-3">
            <div class="flex flex-col gap-1">
              <h1 id="turno-titulo" class="text-2xl font-bold">
                Turno del bus {{ shift.bus.internalNumber }}
              </h1>
              <p class="flex flex-wrap items-center gap-2 text-sm text-muted">
                {{ shift.driver.fullName }} · Línea {{ shift.line.code }}
                <span class="chip" [class]="statusClasses[shift.status]">{{
                  statusLabels[shift.status]
                }}</span>
              </p>
            </div>
            <div class="flex flex-wrap gap-2">
              <button type="button" class="btn btn-secondary" (click)="refresh()">
                Actualizar
              </button>
              @if (canOperate() && shift.status === 'Active') {
                <button type="button" class="btn btn-danger" (click)="forceClose(shift)">
                  Cerrar a la fuerza
                </button>
              }
            </div>
          </div>

          <div aria-live="polite">
            @if (notice(); as message) {
              <p class="alert-info" role="status">{{ message }}</p>
            }
          </div>

          @if (shift.status === 'ForceClosed') {
            <div class="alert-warning">
              <p class="font-semibold">Cerrado por la central</p>
              <p>{{ shift.closeNote ?? 'Sin nota.' }}</p>
            </div>
          } @else if (shift.closeNote) {
            <p class="alert-warning">{{ shift.closeNote }}</p>
          }

          <dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-[auto_1fr]">
            <dt class="text-muted">Chofer</dt>
            <dd>
              <a
                class="text-primary hover:underline"
                [routerLink]="['/flota/choferes', shift.driver.id]"
                >{{ shift.driver.fullName }}</a
              >
            </dd>
            <dt class="text-muted">Bus</dt>
            <dd>
              <a class="text-primary hover:underline" [routerLink]="['/flota/buses', shift.bus.id]"
                >Bus {{ shift.bus.internalNumber }}</a
              >
              · <span class="font-mono">{{ shift.bus.plate }}</span>
            </dd>
            <dt class="text-muted">Línea</dt>
            <dd>{{ shift.line.code }} · {{ shift.line.name }}</dd>
            <dt class="text-muted">Inicio</dt>
            <dd>
              {{ shift.startedAt | laPaz }}
              <span class="text-muted">
                · {{ shift.startedByUserId ? 'abierto por la central' : 'desde la app del chofer' }}
              </span>
            </dd>
            <dt class="text-muted">Fin</dt>
            <dd>{{ shift.endedAt ? (shift.endedAt | laPaz) : 'En curso' }}</dd>
            <dt class="text-muted">Duración</dt>
            <dd>{{ duration() }}</dd>
            <dt class="text-muted">Distancia</dt>
            <dd>{{ totalDistance() }}</dd>
          </dl>
        </section>

        <section class="card flex flex-col gap-3 p-5" aria-labelledby="vueltas-titulo">
          <h2 id="vueltas-titulo" class="text-lg font-bold">Vueltas ({{ shift.trips.length }})</h2>
          @if (shift.trips.length === 0) {
            <p class="text-sm text-muted">El turno no tiene vueltas registradas.</p>
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[640px]">
                <caption class="sr-only">
                  Vueltas del turno
                </caption>
                <thead>
                  <tr>
                    <th scope="col">N.º</th>
                    <th scope="col">Sentido</th>
                    <th scope="col">Inicio</th>
                    <th scope="col">Fin</th>
                    <th scope="col">Duración</th>
                    <th scope="col">Distancia</th>
                    <th scope="col"><span class="sr-only">Rastro</span></th>
                  </tr>
                </thead>
                <tbody>
                  @for (row of tripRows(); track row.trip.id) {
                    <tr [class.bg-primary-soft]="selectedTripId() === row.trip.id">
                      <th scope="row" class="px-3 py-3 font-semibold">{{ row.trip.sequence }}</th>
                      <td>{{ row.direction }}</td>
                      <td class="whitespace-nowrap">{{ row.trip.startedAt | laPaz: 'time' }}</td>
                      <td class="whitespace-nowrap">
                        {{ row.trip.endedAt ? (row.trip.endedAt | laPaz: 'time') : 'En curso' }}
                      </td>
                      <td class="whitespace-nowrap">{{ row.duration }}</td>
                      <td class="whitespace-nowrap">{{ row.distance }}</td>
                      <td>
                        <button
                          type="button"
                          class="btn-link"
                          [attr.aria-pressed]="selectedTripId() === row.trip.id"
                          (click)="toggleTrip(row.trip.id)"
                        >
                          {{
                            selectedTripId() === row.trip.id
                              ? 'Ver todo el turno'
                              : 'Ver en el mapa'
                          }}
                          <span class="sr-only"> la vuelta {{ row.trip.sequence }}</span>
                        </button>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <p class="text-xs text-muted">
              La distancia de cada vuelta se calcula unos minutos después de que termina.
            </p>
          }
        </section>

        <section class="card flex flex-col gap-3 p-5" aria-labelledby="rastro-titulo">
          <div class="flex flex-wrap items-baseline justify-between gap-2">
            <h2 id="rastro-titulo" class="text-lg font-bold">Recorrido</h2>
            <p class="flex items-center gap-2 text-sm text-muted" aria-live="polite">
              <span
                class="h-1 w-5 shrink-0 rounded-full bg-user-location"
                aria-hidden="true"
              ></span>
              {{ trackText() }}
            </p>
          </div>
          <app-shift-track-map
            class="h-80 overflow-hidden rounded-control sm:h-96"
            [label]="trackLabel()"
            [geometry]="trackGeometry()"
          />
        </section>
      } @else {
        <p class="text-sm text-muted" role="status">Cargando turno…</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShiftDetail {
  private readonly shiftsService = inject(ShiftsService);
  private readonly dialog = inject(Dialog);
  private readonly session = inject(SessionStore);

  readonly id = input.required<string>();

  protected readonly statusLabels = SHIFT_STATUS_LABELS;
  protected readonly statusClasses = SHIFT_STATUS_CLASSES;
  protected readonly canOperate = computed(() => canOperateShifts(this.session.role()));
  protected readonly notice = signal<string | null>(
    (inject(Router).currentNavigation()?.extras.state?.['notice'] as string | undefined) ?? null,
  );
  protected readonly selectedTripId = signal<string | null>(null);

  protected readonly shiftResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.shiftsService.getShift({ id: params }),
  });

  protected readonly trackResource = rxResource({
    params: () => ({ id: this.id(), tripId: this.selectedTripId() ?? undefined }),
    stream: ({ params }) => this.shiftsService.getShiftTrack(params),
  });

  protected readonly shift = computed(() =>
    this.shiftResource.hasValue() ? this.shiftResource.value() : undefined,
  );
  protected readonly notFound = computed(() => isProblem(this.shiftResource.error(), 404));
  protected readonly errorMessage = computed(() => problemMessage(this.shiftResource.error()));

  protected readonly duration = computed(() => {
    const shift = this.shift();
    return shift ? formatDuration(shift.startedAt, shift.endedAt) : '—';
  });

  protected readonly tripRows = computed<TripRow[]>(() =>
    (this.shift()?.trips ?? []).map((trip) => ({
      trip,
      direction: DIRECTION_LABELS[trip.direction],
      duration: formatDuration(trip.startedAt, trip.endedAt),
      distance:
        trip.distanceM !== null
          ? formatKm(trip.distanceM)
          : trip.endedAt
            ? 'Calculando…'
            : 'En curso',
    })),
  );

  protected readonly totalDistance = computed(() => {
    const trips = this.shift()?.trips ?? [];
    const measured = trips.filter((trip) => trip.distanceM !== null);
    if (measured.length === 0) {
      return trips.length === 0 ? '—' : 'Aún sin calcular';
    }
    const total = formatKm(measured.reduce((sum, trip) => sum + (trip.distanceM ?? 0), 0));
    return measured.length < trips.length
      ? `${total} (${measured.length} de ${trips.length} vueltas calculadas)`
      : total;
  });

  protected readonly trackGeometry = computed(() =>
    this.trackResource.hasValue() ? this.trackResource.value().geometry : null,
  );

  protected readonly trackLabel = computed(() => {
    const shift = this.shift();
    return shift
      ? `Mapa con el recorrido del turno del bus ${shift.bus.internalNumber}`
      : 'Mapa del recorrido';
  });

  protected readonly trackText = computed(() => {
    const trip = this.shift()?.trips.find((item) => item.id === this.selectedTripId());
    const subject = trip ? `de la vuelta ${trip.sequence}` : 'del turno';
    if (this.trackResource.isLoading()) {
      return `Cargando el recorrido ${subject}…`;
    }
    if (this.trackResource.status() === 'error') {
      return `No se pudo cargar el recorrido ${subject}.`;
    }
    return this.trackGeometry()
      ? `Recorrido ${subject}`
      : `Sin posiciones suficientes para dibujar el recorrido ${subject}.`;
  });

  protected toggleTrip(tripId: string): void {
    this.selectedTripId.update((current) => (current === tripId ? null : tripId));
  }

  protected refresh(): void {
    this.notice.set(null);
    this.shiftResource.reload();
    this.trackResource.reload();
  }

  protected async forceClose(shift: ShiftDetailResponse): Promise<void> {
    this.notice.set(null);
    const closed = await openForceClose(this.dialog, {
      shiftId: shift.id,
      busLabel: `bus ${shift.bus.internalNumber}`,
      driverName: shift.driver.fullName,
    });
    if (closed) {
      this.shiftResource.set(closed);
      this.trackResource.reload();
      this.notice.set('Turno cerrado.');
    }
  }
}
