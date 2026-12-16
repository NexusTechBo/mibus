import { Dialog } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { LowerCasePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { DriverDetailResponse } from '../../../api/models/driver-detail-response';
import { DriversService } from '../../../api/services/drivers.service';
import { canManageFleet } from '../../../core/auth/roles';
import { SessionStore } from '../../../core/auth/session.store';
import { laPazToday } from '../../../shared/format/date-time';
import { DateOnlyPipe, LaPazPipe } from '../../../shared/format/format.pipes';
import { RELOADED_RECORD_NOTICE } from '../../../shared/forms/concurrency';
import { isProblem, problemMessage } from '../../../shared/forms/problem-details';
import { confirmAction } from '../../../shared/ui/confirm-dialog';
import { Icon } from '../../../shared/ui/icon';
import { DRIVER_STATUS_CLASSES, DRIVER_STATUS_LABELS } from '../fleet-labels';
import { openDriverForm, showPin } from './driver-dialogs';
import { licenseStatus } from './license';

@Component({
  selector: 'app-driver-detail',
  imports: [RouterLink, Icon, LaPazPipe, DateOnlyPipe, LowerCasePipe],
  template: `
    <div class="flex flex-col gap-4">
      <a routerLink="/flota/choferes" class="btn-link self-start">
        <app-icon name="chevronLeft" [size]="16" />
        Volver a choferes
      </a>

      @if (driverResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-5" role="alert">
          @if (notFound()) {
            <h2 class="text-lg font-bold">No encontramos este chofer</h2>
            <p class="text-sm text-muted">No existe o pertenece a otra central.</p>
          } @else {
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="driverResource.reload()">
              Reintentar
            </button>
          }
        </div>
      } @else if (driver(); as driver) {
        <section class="card flex flex-col gap-5 p-5" aria-labelledby="chofer-titulo">
          <div class="flex flex-wrap items-start justify-between gap-3">
            <div class="flex flex-col gap-1">
              <h2 id="chofer-titulo" class="text-xl font-bold">{{ driver.fullName }}</h2>
              <p class="flex flex-wrap items-center gap-2 text-sm text-muted">
                CI <span class="font-mono">{{ driver.ci }}</span>
                <span class="chip" [class]="statusClasses[driver.status]">{{
                  statusLabels[driver.status]
                }}</span>
              </p>
            </div>
            @if (canManage()) {
              <div class="flex flex-wrap gap-2">
                <button type="button" class="btn btn-secondary" (click)="edit(driver)">
                  Editar
                </button>
                <button type="button" class="btn btn-secondary" (click)="resetPin(driver)">
                  Restablecer PIN
                </button>
                @if (driver.device) {
                  <button type="button" class="btn btn-secondary" (click)="unlink(driver)">
                    Desvincular celular
                  </button>
                }
                @if (driver.status === 'Active') {
                  <button type="button" class="btn btn-danger" (click)="setSuspended(driver, true)">
                    Suspender
                  </button>
                } @else {
                  <button
                    type="button"
                    class="btn btn-primary"
                    (click)="setSuspended(driver, false)"
                  >
                    Reactivar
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

          @if (license(); as status) {
            @if (status.state === 'expired') {
              <p class="alert-danger">
                La licencia venció el {{ driver.licenseExpiresOn | dateOnly }}: el chofer no puede
                iniciar turnos hasta que se actualice la fecha.
              </p>
            } @else if (status.state === 'expiring') {
              <p class="alert-warning">
                La licencia vence el {{ driver.licenseExpiresOn | dateOnly }} ({{
                  status.label | lowercase
                }}).
              </p>
            }
          }

          <dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-[auto_1fr]">
            <dt class="text-muted">Teléfono</dt>
            <dd>{{ driver.phone }}</dd>
            <dt class="text-muted">Licencia</dt>
            <dd>
              N.º {{ driver.licenseNumber }} · categoría {{ driver.licenseCategory }} · vence el
              {{ driver.licenseExpiresOn | dateOnly }}
            </dd>
            <dt class="text-muted">Celular vinculado</dt>
            <dd>
              @if (driver.device; as device) {
                {{ device.model ?? 'Modelo desconocido' }} · desde {{ device.boundAt | laPaz }}
              } @else {
                <span class="text-muted"
                  >Sin vincular: se vincula el celular con el que entre por primera vez.</span
                >
              }
            </dd>
            <dt class="text-muted">Último ingreso a la app</dt>
            <dd>{{ driver.lastLoginAt ? (driver.lastLoginAt | laPaz) : 'Nunca' }}</dd>
            <dt class="text-muted">Registrado</dt>
            <dd>{{ driver.createdAt | laPaz }}</dd>
          </dl>

          <a
            class="btn-link self-start"
            routerLink="/turnos"
            [queryParams]="{ driverId: driver.id, lineId: '' }"
            >Ver los turnos de este chofer</a
          >
        </section>
      } @else {
        <p class="text-sm text-muted" role="status">Cargando chofer…</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DriverDetail {
  private readonly driversService = inject(DriversService);
  private readonly dialog = inject(Dialog);
  private readonly session = inject(SessionStore);

  readonly id = input.required<string>();

  protected readonly statusLabels = DRIVER_STATUS_LABELS;
  protected readonly statusClasses = DRIVER_STATUS_CLASSES;
  protected readonly canManage = computed(() => canManageFleet(this.session.role()));
  protected readonly notice = signal<string | null>(null);

  protected readonly driverResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.driversService.getDriver({ id: params }),
  });

  protected readonly driver = computed(() =>
    this.driverResource.hasValue() ? this.driverResource.value() : undefined,
  );
  protected readonly license = computed(() => {
    const driver = this.driver();
    return driver ? licenseStatus(driver.licenseExpiresOn, laPazToday()) : null;
  });
  protected readonly notFound = computed(() => isProblem(this.driverResource.error(), 404));
  protected readonly errorMessage = computed(() => problemMessage(this.driverResource.error()));

  protected async edit(driver: DriverDetailResponse): Promise<void> {
    this.notice.set(null);
    const result = await openDriverForm(this.dialog, driver);
    if (result) {
      this.driverResource.set(result.driver);
      this.notice.set('Cambios guardados.');
    }
  }

  protected async resetPin(driver: DriverDetailResponse): Promise<void> {
    this.notice.set(null);
    let pin = null as string | null;
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Restablecer el PIN de ${driver.fullName}?`,
      message:
        'Se generará un PIN nuevo y se cerrarán las sesiones abiertas del chofer. El PIN anterior dejará de funcionar.',
      confirmLabel: 'Restablecer PIN',
      busyLabel: 'Restableciendo…',
      action: async () => {
        pin = (await firstValueFrom(this.driversService.resetDriverPin({ id: driver.id }))).pin;
      },
    });
    if (confirmed && pin) {
      this.driverResource.reload();
      await showPin(this.dialog, { driverName: driver.fullName, pin, reason: 'reset' });
      this.notice.set('PIN restablecido.');
    }
  }

  protected async unlink(driver: DriverDetailResponse): Promise<void> {
    this.notice.set(null);
    const confirmed = await confirmAction(this.dialog, {
      title: '¿Desvincular el celular?',
      message: `Se cerrarán las sesiones de ${driver.fullName}. El próximo celular con el que entre quedará vinculado.`,
      confirmLabel: 'Desvincular',
      busyLabel: 'Desvinculando…',
      action: () => firstValueFrom(this.driversService.unlinkDriverDevice({ id: driver.id })),
    });
    if (confirmed) {
      this.driverResource.reload();
      this.notice.set('Celular desvinculado.');
    }
  }

  private reloadAfterConflict(): void {
    this.driverResource.reload();
    this.notice.set(RELOADED_RECORD_NOTICE);
  }

  protected async setSuspended(driver: DriverDetailResponse, suspend: boolean): Promise<void> {
    this.notice.set(null);
    let updated = null as DriverDetailResponse | null;
    const confirmed = await confirmAction(this.dialog, {
      title: suspend ? `¿Suspender a ${driver.fullName}?` : `¿Reactivar a ${driver.fullName}?`,
      message: suspend
        ? 'No podrá entrar a la app ni iniciar turnos. Se cerrarán sus sesiones y su turno activo, si tiene uno.'
        : 'Podrá volver a entrar a la app e iniciar turnos.',
      confirmLabel: suspend ? 'Suspender' : 'Reactivar',
      busyLabel: 'Guardando…',
      tone: suspend ? 'danger' : 'primary',
      reload: () => this.reloadAfterConflict(),
      action: async () => {
        updated = await firstValueFrom(
          this.driversService.updateDriver({
            id: driver.id,
            body: {
              fullName: driver.fullName,
              ci: driver.ci,
              phone: driver.phone,
              licenseNumber: driver.licenseNumber,
              licenseCategory: driver.licenseCategory,
              licenseExpiresOn: driver.licenseExpiresOn,
              status: suspend ? 'Suspended' : 'Active',
              version: driver.version,
            },
          }),
        );
      },
    });
    if (confirmed && updated) {
      this.driverResource.set(updated);
      this.notice.set(suspend ? 'Chofer suspendido.' : 'Chofer reactivado.');
    }
  }
}
