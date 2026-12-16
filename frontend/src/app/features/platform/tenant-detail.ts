import { Dialog } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { TenantAdminSummary } from '../../api/models/tenant-admin-summary';
import { TenantDetailResponse } from '../../api/models/tenant-detail-response';
import { PlatformTenantsService } from '../../api/services/platform-tenants.service';
import { USER_STATUS_CLASSES, USER_STATUS_LABELS } from '../../core/auth/roles';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { RELOADED_RECORD_NOTICE } from '../../shared/forms/concurrency';
import { isProblem, problemMessage } from '../../shared/forms/problem-details';
import { confirmAction } from '../../shared/ui/confirm-dialog';
import { Icon } from '../../shared/ui/icon';
import { showTemporaryPassword } from '../../shared/ui/one-time-secret-dialog';
import { TENANT_STATUS_CLASSES, TENANT_STATUS_LABELS } from './platform-labels';
import { openTenantAdmin, openTenantRename } from './tenant-dialogs';

export const SUSPEND_MESSAGE =
  'Todos sus usuarios del panel y sus choferes perderán el acceso: no podrán volver a entrar y sus sesiones abiertas terminarán en unos minutos (como máximo 15). La app del pasajero dejará de mostrar sus líneas. Los turnos activos no se cierran en el momento: se cierran solos tras 60 minutos sin señal. Puede reactivarla cuando quiera.';

@Component({
  selector: 'app-tenant-detail',
  imports: [RouterLink, Icon, LaPazPipe],
  template: `
    <div class="flex flex-col gap-4">
      <a routerLink="/plataforma" class="btn-link self-start">
        <app-icon name="chevronLeft" [size]="16" />
        Volver a centrales
      </a>

      <div aria-live="polite">
        @if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
      </div>

      @if (tenantResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-5" role="alert">
          @if (notFound()) {
            <h2 class="text-lg font-bold">No encontramos esta central</h2>
            <p class="text-sm text-muted">Puede que el enlace esté mal escrito.</p>
          } @else {
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="tenantResource.reload()">
              Reintentar
            </button>
          }
        </div>
      } @else if (tenant(); as tenant) {
        <section class="card flex flex-col gap-4 p-5" aria-labelledby="central-titulo">
          <div class="flex flex-wrap items-start justify-between gap-3">
            <div class="flex flex-col gap-1">
              <h1 id="central-titulo" class="text-[28px] font-bold tracking-tight">
                {{ tenant.name }}
              </h1>
              <span class="chip self-start" [class]="statusClasses[tenant.status]">{{
                statusLabels[tenant.status]
              }}</span>
            </div>
            <div class="flex flex-wrap gap-2">
              <button type="button" class="btn btn-secondary" (click)="rename(tenant)">
                Renombrar
              </button>
              @if (tenant.status === 'Active') {
                <button type="button" class="btn btn-danger" (click)="setStatus(tenant, true)">
                  Suspender
                </button>
              } @else {
                <button type="button" class="btn btn-primary" (click)="setStatus(tenant, false)">
                  Reactivar
                </button>
              }
            </div>
          </div>
          @if (tenant.status === 'Suspended') {
            <p class="alert-warning">
              La central está suspendida: sus usuarios y choferes no pueden entrar y sus líneas no
              se muestran al pasajero.
            </p>
          }
          <dl class="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-[auto_1fr]">
            <dt class="text-muted">Identificador</dt>
            <dd class="font-mono">{{ tenant.slug }}</dd>
            <dt class="text-muted">Alta</dt>
            <dd>{{ tenant.createdAt | laPaz }}</dd>
            <dt class="text-muted">Última modificación</dt>
            <dd>{{ tenant.updatedAt | laPaz }}</dd>
          </dl>
        </section>

        <section class="card flex flex-col" aria-labelledby="administradores-titulo">
          <div
            class="flex flex-wrap items-center justify-between gap-3 border-b border-divider p-4"
          >
            <h2 id="administradores-titulo" class="text-lg font-bold">Administradores</h2>
            <button type="button" class="btn btn-primary btn-sm" (click)="addAdmin(tenant)">
              <app-icon name="plus" [size]="16" />
              Agregar administrador
            </button>
          </div>
          @if (tenant.admins.length === 0) {
            <p class="p-4 text-sm text-muted">La central no tiene administradores.</p>
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[640px]">
                <caption class="sr-only">
                  Administradores de la central
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Nombre</th>
                    <th scope="col">Correo</th>
                    <th scope="col">Estado</th>
                    <th scope="col">2FA</th>
                    <th scope="col"><span class="sr-only">Acciones</span></th>
                  </tr>
                </thead>
                <tbody>
                  @for (admin of tenant.admins; track admin.id) {
                    <tr [attr.data-admin]="admin.email">
                      <th scope="row" class="px-3 py-3 font-semibold">{{ admin.fullName }}</th>
                      <td>{{ admin.email }}</td>
                      <td>
                        <span class="chip" [class]="adminStatusClasses[admin.status]">{{
                          adminStatusLabels[admin.status]
                        }}</span>
                      </td>
                      <td>
                        <span
                          class="chip"
                          [class]="
                            admin.mfaEnabled
                              ? 'bg-occupancy-empty-bg text-occupancy-empty'
                              : 'bg-warning-bg text-warning'
                          "
                          >{{ admin.mfaEnabled ? 'Configurada' : 'Pendiente' }}</span
                        >
                      </td>
                      <td class="text-right">
                        @if (admin.status === 'Active') {
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [attr.aria-label]="'Restablecer el acceso de ' + admin.fullName"
                            (click)="resetAccess(tenant, admin)"
                          >
                            Restablecer acceso
                          </button>
                        } @else {
                          <span class="text-sm text-muted" data-testid="disabled-admin-hint"
                            >Deshabilitado: lo habilita otro administrador de la central, o agregue
                            uno nuevo.</span
                          >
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
        <p class="text-sm text-muted" role="status">Cargando central…</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TenantDetail {
  private readonly tenantsService = inject(PlatformTenantsService);
  private readonly dialog = inject(Dialog);
  readonly id = input.required<string>();

  protected readonly statusLabels = TENANT_STATUS_LABELS;
  protected readonly statusClasses = TENANT_STATUS_CLASSES;
  protected readonly adminStatusLabels = USER_STATUS_LABELS;
  protected readonly adminStatusClasses = USER_STATUS_CLASSES;
  protected readonly notice = signal<string | null>(
    (inject(Router).currentNavigation()?.extras.state?.['notice'] as string | undefined) ?? null,
  );

  protected readonly tenantResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.tenantsService.getTenant({ id: params }),
  });
  protected readonly tenant = computed(() =>
    this.tenantResource.hasValue() ? this.tenantResource.value() : undefined,
  );
  protected readonly notFound = computed(() => isProblem(this.tenantResource.error(), 404));
  protected readonly errorMessage = computed(() => problemMessage(this.tenantResource.error()));

  protected async rename(tenant: TenantDetailResponse): Promise<void> {
    this.notice.set(null);
    const saved = await openTenantRename(this.dialog, tenant);
    if (saved) {
      this.tenantResource.reload();
      this.notice.set(`La central ahora se llama ${saved.name}.`);
    }
  }

  protected async setStatus(tenant: TenantDetailResponse, suspend: boolean): Promise<void> {
    this.notice.set(null);
    const confirmed = await confirmAction(this.dialog, {
      title: suspend ? `¿Suspender ${tenant.name}?` : `¿Reactivar ${tenant.name}?`,
      message: suspend
        ? SUSPEND_MESSAGE
        : 'Sus usuarios y choferes podrán volver a entrar con sus credenciales y sus líneas volverán a mostrarse al pasajero.',
      confirmLabel: suspend ? 'Suspender' : 'Reactivar',
      busyLabel: 'Guardando…',
      tone: suspend ? 'danger' : 'primary',
      reload: () => {
        this.tenantResource.reload();
        this.notice.set(RELOADED_RECORD_NOTICE);
      },
      action: () =>
        firstValueFrom(
          this.tenantsService.updateTenant({
            id: tenant.id,
            body: {
              name: tenant.name,
              status: suspend ? 'Suspended' : 'Active',
              version: tenant.version,
            },
          }),
        ),
    });
    if (confirmed) {
      this.tenantResource.reload();
      this.notice.set(suspend ? 'Central suspendida.' : 'Central reactivada.');
    }
  }

  protected async addAdmin(tenant: TenantDetailResponse): Promise<void> {
    this.notice.set(null);
    const created = await openTenantAdmin(this.dialog, {
      tenantId: tenant.id,
      tenantName: tenant.name,
    });
    if (!created) {
      return;
    }
    this.tenantResource.reload();
    await showTemporaryPassword(this.dialog, {
      title: 'Administrador agregado',
      fullName: created.user.fullName,
      email: created.user.email,
      password: created.temporaryPassword,
    });
    this.notice.set(`${created.user.fullName} ya es administrador de ${tenant.name}.`);
  }

  protected async resetAccess(
    tenant: TenantDetailResponse,
    admin: TenantAdminSummary,
  ): Promise<void> {
    this.notice.set(null);
    let temporaryPassword: string | null = null;
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Restablecer el acceso de ${admin.fullName}?`,
      message:
        'Se generará una contraseña temporal, se borrarán su verificación en dos pasos y sus códigos de recuperación, y sus sesiones abiertas terminarán en unos minutos (como máximo 15). Al entrar deberá cambiar la contraseña y configurar de nuevo la verificación en dos pasos.',
      confirmLabel: 'Restablecer acceso',
      busyLabel: 'Restableciendo…',
      tone: 'danger',
      action: async () => {
        temporaryPassword = (
          await firstValueFrom(
            this.tenantsService.resetTenantAdminAccess({ tenantId: tenant.id, userId: admin.id }),
          )
        ).temporaryPassword;
      },
    });
    if (!confirmed || temporaryPassword === null) {
      return;
    }
    this.tenantResource.reload();
    await showTemporaryPassword(this.dialog, {
      title: 'Acceso restablecido',
      fullName: admin.fullName,
      email: admin.email,
      password: temporaryPassword,
    });
    this.notice.set(`Acceso de ${admin.fullName} restablecido.`);
  }
}
