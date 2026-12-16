import { Dialog } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { BusResponse } from '../../../api/models/bus-response';
import { BusStatus } from '../../../api/models/bus-status';
import { BusesService } from '../../../api/services/buses.service';
import { canManageFleet } from '../../../core/auth/roles';
import { SessionStore } from '../../../core/auth/session.store';
import { DIRECTION_LABELS } from '../../../shared/format/direction';
import { LaPazPipe } from '../../../shared/format/format.pipes';
import { RELOADED_RECORD_NOTICE } from '../../../shared/forms/concurrency';
import { isProblem, problemMessage } from '../../../shared/forms/problem-details';
import { confirmAction } from '../../../shared/ui/confirm-dialog';
import { dialogResult, openPanelDialog } from '../../../shared/ui/dialog';
import { Icon } from '../../../shared/ui/icon';
import { BUS_STATUS_CLASSES, BUS_STATUS_LABELS, VEHICLE_TYPE_LABELS } from '../fleet-labels';
import { BusFormData, BusFormDialog } from './bus-form-dialog';

interface StatusAction {
  status: BusStatus;
  label: string;
  title: string;
  message: string;
  confirmLabel: string;
  tone: 'primary' | 'danger';
  done: string;
}

@Component({
  selector: 'app-bus-detail',
  imports: [RouterLink, Icon, LaPazPipe],
  template: `
    <div class="flex flex-col gap-4">
      <a routerLink="/flota/buses" class="btn-link self-start">
        <app-icon name="chevronLeft" [size]="16" />
        Volver a buses
      </a>

      @if (busResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-5" role="alert">
          @if (notFound()) {
            <h2 class="text-lg font-bold">No encontramos este bus</h2>
            <p class="text-sm text-muted">No existe o pertenece a otra central.</p>
          } @else {
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="busResource.reload()">
              Reintentar
            </button>
          }
        </div>
      } @else if (bus(); as bus) {
        <section class="card flex flex-col gap-5 p-5" aria-labelledby="bus-titulo">
          <div class="flex flex-wrap items-start justify-between gap-3">
            <div class="flex flex-col gap-1">
              <h2 id="bus-titulo" class="text-xl font-bold">Bus {{ bus.internalNumber }}</h2>
              <p class="flex flex-wrap items-center gap-2 text-sm text-muted">
                <span class="font-mono">{{ bus.plate }}</span>
                · Línea {{ bus.lineCode }}
                <span class="chip" [class]="statusClasses[bus.status]">{{
                  statusLabels[bus.status]
                }}</span>
              </p>
            </div>
            @if (canManage() && bus.status !== 'Retired') {
              <div class="flex flex-wrap gap-2">
                <button type="button" class="btn btn-secondary" (click)="edit(bus)">Editar</button>
                @for (action of actions(); track action.status) {
                  <button
                    type="button"
                    class="btn"
                    [class.btn-secondary]="action.tone !== 'danger'"
                    [class.btn-danger]="action.tone === 'danger'"
                    (click)="changeStatus(bus, action)"
                  >
                    {{ action.label }}
                  </button>
                }
              </div>
            }
          </div>

          <div aria-live="polite">
            @if (notice(); as message) {
              <p class="alert-info" role="status">{{ message }}</p>
            }
          </div>

          @if (bus.status === 'Retired') {
            <p class="alert-warning">
              El bus está dado de baja: no se puede modificar y su placa y número interno quedaron
              libres.
            </p>
          }

          <dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-[auto_1fr]">
            <dt class="text-muted">Chofer de turno</dt>
            <dd>
              @if (bus.activeShift; as shift) {
                <a
                  class="font-semibold text-primary hover:underline"
                  [routerLink]="['/flota/choferes', shift.driverId]"
                  >{{ shift.driverName }}</a
                >
                · {{ directionLabels[shift.direction] }} · desde {{ shift.startedAt | laPaz }} ·
                <a class="text-primary hover:underline" [routerLink]="['/turnos', shift.id]"
                  >Ver turno</a
                >
              } @else {
                <span class="text-muted">Sin turno</span>
              }
            </dd>
            <dt class="text-muted">Propietario</dt>
            <dd>
              @if (bus.ownerId) {
                <a
                  class="text-primary hover:underline"
                  [routerLink]="['/flota/propietarios', bus.ownerId]"
                  >{{ bus.ownerName }}</a
                >
              } @else {
                <span class="text-muted">Sin propietario</span>
              }
            </dd>
            <dt class="text-muted">Tipo de vehículo</dt>
            <dd>{{ vehicleLabels[bus.vehicleType] }}</dd>
            <dt class="text-muted">Capacidad</dt>
            <dd>{{ bus.capacity }} pasajeros</dd>
            <dt class="text-muted">Registrado</dt>
            <dd>{{ bus.createdAt | laPaz }}</dd>
            <dt class="text-muted">Última modificación</dt>
            <dd>{{ bus.updatedAt | laPaz }}</dd>
          </dl>

          <a
            class="btn-link self-start"
            routerLink="/turnos"
            [queryParams]="{ busId: bus.id, lineId: bus.lineId }"
            >Ver los turnos de este bus</a
          >
        </section>
      } @else {
        <p class="text-sm text-muted" role="status">Cargando bus…</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BusDetail {
  private readonly busesService = inject(BusesService);
  private readonly dialog = inject(Dialog);
  private readonly session = inject(SessionStore);

  readonly id = input.required<string>();

  protected readonly statusLabels = BUS_STATUS_LABELS;
  protected readonly statusClasses = BUS_STATUS_CLASSES;
  protected readonly vehicleLabels = VEHICLE_TYPE_LABELS;
  protected readonly directionLabels = DIRECTION_LABELS;
  protected readonly canManage = computed(() => canManageFleet(this.session.role()));
  protected readonly notice = signal<string | null>(null);

  protected readonly busResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.busesService.getBus({ id: params }),
  });

  protected readonly bus = computed(() =>
    this.busResource.hasValue() ? this.busResource.value() : undefined,
  );
  protected readonly notFound = computed(() => isProblem(this.busResource.error(), 404));
  protected readonly errorMessage = computed(() => problemMessage(this.busResource.error()));

  protected readonly actions = computed<StatusAction[]>(() => {
    const bus = this.bus();
    if (!bus) {
      return [];
    }
    const shiftNote = bus.activeShift
      ? ` Su turno activo con ${bus.activeShift.driverName} se cerrará.`
      : '';
    const retire: StatusAction = {
      status: 'Retired',
      label: 'Dar de baja',
      title: `¿Dar de baja el bus ${bus.internalNumber}?`,
      message: `La baja es definitiva: el bus ya no se podrá modificar ni usar en turnos, y su placa y número interno quedarán libres.${shiftNote}`,
      confirmLabel: 'Dar de baja',
      tone: 'danger',
      done: `Bus ${bus.internalNumber} dado de baja.`,
    };
    if (bus.status === 'Active') {
      return [
        {
          status: 'Workshop',
          label: 'Enviar a taller',
          title: `¿Enviar el bus ${bus.internalNumber} a taller?`,
          message: `Mientras esté en taller ningún chofer podrá iniciar turno con él.${shiftNote}`,
          confirmLabel: 'Enviar a taller',
          tone: 'primary',
          done: `Bus ${bus.internalNumber} enviado a taller.`,
        },
        retire,
      ];
    }
    if (bus.status === 'Workshop') {
      return [
        {
          status: 'Active',
          label: 'Volver a servicio',
          title: `¿Volver a poner en servicio el bus ${bus.internalNumber}?`,
          message: 'Los choferes podrán volver a iniciar turno con él.',
          confirmLabel: 'Volver a servicio',
          tone: 'primary',
          done: `Bus ${bus.internalNumber} de vuelta en servicio.`,
        },
        retire,
      ];
    }
    return [];
  });

  protected async edit(bus: BusResponse): Promise<void> {
    this.notice.set(null);
    const saved = await dialogResult(
      openPanelDialog<BusResponse, BusFormData, BusFormDialog>(this.dialog, BusFormDialog, {
        bus,
        defaultLineId: bus.lineId,
      }),
    );
    if (saved) {
      this.busResource.set(saved);
      this.notice.set('Cambios guardados.');
    }
  }

  private reloadAfterConflict(): void {
    this.busResource.reload();
    this.notice.set(RELOADED_RECORD_NOTICE);
  }

  protected async changeStatus(bus: BusResponse, action: StatusAction): Promise<void> {
    this.notice.set(null);
    let updated = null as BusResponse | null;
    const confirmed = await confirmAction(this.dialog, {
      title: action.title,
      message: action.message,
      confirmLabel: action.confirmLabel,
      busyLabel: 'Guardando…',
      tone: action.tone,
      reload: () => this.reloadAfterConflict(),
      action: async () => {
        updated = await firstValueFrom(
          this.busesService.updateBus({
            id: bus.id,
            body: {
              lineId: bus.lineId,
              plate: bus.plate,
              internalNumber: bus.internalNumber,
              vehicleType: bus.vehicleType,
              capacity: bus.capacity,
              ownerId: bus.ownerId,
              status: action.status,
              version: bus.version,
            },
          }),
        );
      },
    });
    if (confirmed && updated) {
      this.busResource.set(updated);
      this.notice.set(action.done);
    }
  }
}
