import { Dialog } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { OwnerDetailResponse } from '../../../api/models/owner-detail-response';
import { OwnersService } from '../../../api/services/owners.service';
import { canManageFleet } from '../../../core/auth/roles';
import { SessionStore } from '../../../core/auth/session.store';
import { LaPazPipe } from '../../../shared/format/format.pipes';
import { isProblem, problemMessage } from '../../../shared/forms/problem-details';
import { confirmAction } from '../../../shared/ui/confirm-dialog';
import { Icon } from '../../../shared/ui/icon';
import { BUS_STATUS_CLASSES, BUS_STATUS_LABELS } from '../fleet-labels';
import { openOwnerForm } from './owner-form-dialog';

@Component({
  selector: 'app-owner-detail',
  imports: [RouterLink, Icon, LaPazPipe],
  template: `
    <div class="flex flex-col gap-4">
      <a routerLink="/flota/propietarios" class="btn-link self-start">
        <app-icon name="chevronLeft" [size]="16" />
        Volver a propietarios
      </a>

      @if (ownerResource.status() === 'error') {
        <div class="card flex flex-col items-start gap-3 p-5" role="alert">
          @if (notFound()) {
            <h2 class="text-lg font-bold">No encontramos este propietario</h2>
            <p class="text-sm text-muted">No existe, se eliminó o pertenece a otra central.</p>
          } @else {
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="ownerResource.reload()">
              Reintentar
            </button>
          }
        </div>
      } @else if (owner(); as owner) {
        <section class="card flex flex-col gap-5 p-5" aria-labelledby="propietario-titulo">
          <div class="flex flex-wrap items-start justify-between gap-3">
            <div class="flex flex-col gap-1">
              <h2 id="propietario-titulo" class="text-xl font-bold">{{ owner.fullName }}</h2>
              <p class="text-sm text-muted">
                {{ owner.buses.length === 1 ? '1 bus' : owner.buses.length + ' buses' }}
              </p>
            </div>
            @if (canManage()) {
              <div class="flex flex-wrap gap-2">
                <button type="button" class="btn btn-secondary" (click)="edit(owner)">
                  Editar
                </button>
                <button
                  type="button"
                  class="btn btn-danger"
                  [disabled]="owner.buses.length > 0"
                  [attr.aria-describedby]="owner.buses.length > 0 ? 'eliminar-ayuda' : null"
                  (click)="remove(owner)"
                >
                  Eliminar
                </button>
              </div>
            }
          </div>

          <div aria-live="polite">
            @if (notice(); as message) {
              <p class="alert-info" role="status">{{ message }}</p>
            }
          </div>

          @if (canManage() && owner.buses.length > 0) {
            <p id="eliminar-ayuda" class="text-sm text-muted">
              Para eliminarlo, primero asigne sus buses a otro propietario (también cuentan los
              dados de baja).
            </p>
          }

          <dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-[auto_1fr]">
            <dt class="text-muted">CI</dt>
            <dd [class.text-muted]="!owner.ci">{{ owner.ci ?? 'Sin registrar' }}</dd>
            <dt class="text-muted">Teléfono</dt>
            <dd [class.text-muted]="!owner.phone">{{ owner.phone ?? 'Sin registrar' }}</dd>
            <dt class="text-muted">Registrado</dt>
            <dd>{{ owner.createdAt | laPaz }}</dd>
          </dl>

          <div class="flex flex-col gap-2">
            <h3 class="text-base font-bold">Buses</h3>
            @if (owner.buses.length === 0) {
              <p class="text-sm text-muted">
                No tiene buses. Se le asignan desde el formulario de cada bus.
              </p>
            } @else {
              <ul
                class="flex flex-col divide-y divide-divider rounded-control border border-border"
              >
                @for (bus of owner.buses; track bus.id) {
                  <li class="flex flex-wrap items-center justify-between gap-2 px-3 py-2.5 text-sm">
                    <a
                      class="font-semibold text-primary hover:underline"
                      [routerLink]="['/flota/buses', bus.id]"
                      >Bus {{ bus.internalNumber }}</a
                    >
                    <span class="font-mono text-muted">{{ bus.plate }}</span>
                    <span class="text-muted">Línea {{ bus.lineCode }}</span>
                    <span class="chip" [class]="statusClasses[bus.status]">{{
                      statusLabels[bus.status]
                    }}</span>
                  </li>
                }
              </ul>
            }
          </div>
        </section>
      } @else {
        <p class="text-sm text-muted" role="status">Cargando propietario…</p>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OwnerDetail {
  private readonly ownersService = inject(OwnersService);
  private readonly dialog = inject(Dialog);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);

  readonly id = input.required<string>();

  protected readonly statusLabels = BUS_STATUS_LABELS;
  protected readonly statusClasses = BUS_STATUS_CLASSES;
  protected readonly canManage = computed(() => canManageFleet(this.session.role()));
  protected readonly notice = signal<string | null>(null);

  protected readonly ownerResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.ownersService.getOwner({ id: params }),
  });

  protected readonly owner = computed(() =>
    this.ownerResource.hasValue() ? this.ownerResource.value() : undefined,
  );
  protected readonly notFound = computed(() => isProblem(this.ownerResource.error(), 404));
  protected readonly errorMessage = computed(() => problemMessage(this.ownerResource.error()));

  protected async edit(owner: OwnerDetailResponse): Promise<void> {
    this.notice.set(null);
    const saved = await openOwnerForm(this.dialog, owner);
    if (saved) {
      this.ownerResource.set(saved);
      this.notice.set('Cambios guardados.');
    }
  }

  protected async remove(owner: OwnerDetailResponse): Promise<void> {
    this.notice.set(null);
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Eliminar a ${owner.fullName}?`,
      message: 'Se borrará el propietario. Esta acción no se puede deshacer.',
      confirmLabel: 'Eliminar',
      busyLabel: 'Eliminando…',
      tone: 'danger',
      action: () => firstValueFrom(this.ownersService.deleteOwner({ id: owner.id })),
    });
    if (confirmed) {
      await this.router.navigate(['/flota/propietarios'], {
        state: { notice: `Propietario ${owner.fullName} eliminado.` },
      });
    }
  }
}
