import { Dialog } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { UserResponse } from '../../../api/models/user-response';
import { UsersService } from '../../../api/services/users.service';
import { ROLE_LABELS, USER_STATUS_CLASSES, USER_STATUS_LABELS } from '../../../core/auth/roles';
import { SessionStore } from '../../../core/auth/session.store';
import { LaPazPipe } from '../../../shared/format/format.pipes';
import { RELOADED_RECORD_NOTICE } from '../../../shared/forms/concurrency';
import { problemMessage } from '../../../shared/forms/problem-details';
import { confirmAction } from '../../../shared/ui/confirm-dialog';
import { debouncedSearch } from '../../../shared/ui/debounced';
import { EmptyState } from '../../../shared/ui/empty-state';
import { Icon } from '../../../shared/ui/icon';
import { showTemporaryPassword } from '../../../shared/ui/one-time-secret-dialog';
import { Pager } from '../../../shared/ui/pager';
import { openUserForm } from './user-form-dialog';

export const USERS_PAGE_SIZE = 20;

@Component({
  selector: 'app-user-list',
  imports: [RouterLink, Icon, Pager, EmptyState, LaPazPipe],
  template: `
    <section class="flex flex-col gap-4" aria-labelledby="usuarios-titulo">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="usuarios-titulo" class="text-xl font-bold">Usuarios del panel</h2>
          @if (page(); as result) {
            <p class="text-sm text-muted">
              {{ result.total === 1 ? '1 usuario' : result.total + ' usuarios' }}
            </p>
          }
        </div>
        <button type="button" class="btn btn-primary" (click)="create()">
          <app-icon name="plus" [size]="18" />
          Agregar usuario
        </button>
      </div>

      <div aria-live="polite">
        @if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
      </div>

      <div class="card flex flex-col">
        <div class="flex flex-wrap items-end gap-3 border-b border-divider p-4">
          <label class="flex min-w-48 grow flex-col gap-1.5">
            <span class="field-label">Buscar</span>
            <span class="relative">
              <app-icon
                name="search"
                [size]="18"
                class="pointer-events-none absolute top-1/2 left-3 -translate-y-1/2 text-muted"
              />
              <input
                type="search"
                class="field-input pl-9"
                placeholder="Nombre o correo"
                [value]="search()"
                (input)="search.set($any($event.target).value)"
              />
            </span>
          </label>
        </div>

        @if (usersResource.status() === 'error') {
          <div class="flex flex-col items-start gap-3 p-4" role="alert">
            <p class="alert-danger">{{ errorMessage() }}</p>
            <button type="button" class="btn btn-secondary" (click)="usersResource.reload()">
              Reintentar
            </button>
          </div>
        } @else if (page(); as result) {
          @if (result.items.length === 0) {
            <app-empty-state
              heading="Ningún usuario coincide con la búsqueda"
              description="Pruebe con otro nombre o correo."
            >
              <button type="button" class="btn btn-secondary" (click)="search.set('')">
                Quitar búsqueda
              </button>
            </app-empty-state>
          } @else {
            <div class="overflow-x-auto">
              <table class="data-table min-w-[960px]">
                <caption class="sr-only">
                  Usuarios del panel de la central
                </caption>
                <thead>
                  <tr>
                    <th scope="col">Nombre</th>
                    <th scope="col">Correo</th>
                    <th scope="col">Rol</th>
                    <th scope="col">Estado</th>
                    <th scope="col">2FA</th>
                    <th scope="col">Contraseña</th>
                    <th scope="col">Último ingreso</th>
                    <th scope="col"><span class="sr-only">Acciones</span></th>
                  </tr>
                </thead>
                <tbody>
                  @for (user of result.items; track user.id) {
                    <tr class="hover:bg-background" [attr.data-user]="user.email">
                      <th scope="row" class="px-3 py-3 font-semibold">
                        {{ user.fullName }}
                        @if (user.id === currentUserId()) {
                          <span class="text-sm font-normal text-muted">(usted)</span>
                        }
                      </th>
                      <td>{{ user.email }}</td>
                      <td>{{ roleLabels[user.role] }}</td>
                      <td>
                        <span class="chip" [class]="statusClasses[user.status]">{{
                          statusLabels[user.status]
                        }}</span>
                      </td>
                      <td>
                        <span
                          class="chip"
                          [class]="
                            user.mfaEnabled
                              ? 'bg-occupancy-empty-bg text-occupancy-empty'
                              : 'bg-warning-bg text-warning'
                          "
                          >{{ user.mfaEnabled ? 'Configurada' : 'Pendiente' }}</span
                        >
                      </td>
                      <td [class.text-muted]="!user.mustChangePassword">
                        {{ user.mustChangePassword ? 'Debe cambiarla' : '—' }}
                      </td>
                      <td [class.text-muted]="!user.lastLoginAt">
                        {{ user.lastLoginAt ? (user.lastLoginAt | laPaz) : 'Nunca' }}
                      </td>
                      <td>
                        <span class="flex flex-wrap justify-end gap-2">
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [attr.aria-label]="'Editar a ' + user.fullName"
                            (click)="edit(user)"
                          >
                            Editar
                          </button>
                          @if (user.id === currentUserId()) {
                            <a class="btn btn-secondary btn-sm" routerLink="/cuenta">Mi cuenta</a>
                          } @else {
                            <button
                              type="button"
                              class="btn btn-secondary btn-sm"
                              [attr.aria-label]="
                                (user.status === 'Active' ? 'Deshabilitar a ' : 'Habilitar a ') +
                                user.fullName
                              "
                              (click)="toggleStatus(user)"
                            >
                              {{ user.status === 'Active' ? 'Deshabilitar' : 'Habilitar' }}
                            </button>
                            @if (user.status === 'Active') {
                              <button
                                type="button"
                                class="btn btn-secondary btn-sm"
                                [attr.aria-label]="'Restablecer el acceso de ' + user.fullName"
                                (click)="resetAccess(user)"
                              >
                                Restablecer acceso
                              </button>
                            }
                          }
                        </span>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="border-t border-divider p-4">
              <app-pager
                label="Páginas de usuarios"
                [page]="result.page"
                [pageSize]="result.pageSize"
                [total]="result.total"
                (pageChange)="pageNumber.set($event)"
              />
            </div>
          }
        } @else {
          <p class="p-4 text-sm text-muted" role="status">Cargando usuarios…</p>
        }
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserList {
  private readonly usersService = inject(UsersService);
  private readonly session = inject(SessionStore);
  private readonly dialog = inject(Dialog);

  protected readonly roleLabels = ROLE_LABELS;
  protected readonly statusLabels = USER_STATUS_LABELS;
  protected readonly statusClasses = USER_STATUS_CLASSES;
  protected readonly currentUserId = computed(() => this.session.user()?.id ?? null);

  protected readonly notice = signal<string | null>(null);
  protected readonly search = signal('');
  private readonly query = debouncedSearch(this.search);
  protected readonly pageNumber = linkedSignal({ source: this.query, computation: () => 1 });

  protected readonly usersResource = rxResource({
    params: () => ({
      q: this.query() || undefined,
      page: this.pageNumber(),
      pageSize: USERS_PAGE_SIZE,
    }),
    stream: ({ params }) => this.usersService.listUsers(params),
  });

  protected readonly page = computed(() =>
    this.usersResource.hasValue() ? this.usersResource.value() : undefined,
  );
  protected readonly errorMessage = computed(() => problemMessage(this.usersResource.error()));

  private reloadAfterConflict(): void {
    this.usersResource.reload();
    this.notice.set(RELOADED_RECORD_NOTICE);
  }

  protected async create(): Promise<void> {
    this.notice.set(null);
    const result = await openUserForm(this.dialog, { user: null, isSelf: false });
    if (result?.kind !== 'created') {
      return;
    }
    const { user, temporaryPassword } = result.response;
    this.usersResource.reload();
    await showTemporaryPassword(this.dialog, {
      title: 'Usuario agregado',
      fullName: user.fullName,
      email: user.email,
      password: temporaryPassword,
    });
    this.notice.set(`Usuario ${user.fullName} agregado.`);
  }

  protected async edit(user: UserResponse): Promise<void> {
    this.notice.set(null);
    const isSelf = user.id === this.currentUserId();
    const result = await openUserForm(this.dialog, { user, isSelf });
    if (result?.kind !== 'updated') {
      return;
    }
    this.usersResource.reload();
    if (isSelf) {
      void this.session.reloadProfile();
    }
    this.notice.set(`Cambios de ${result.user.fullName} guardados.`);
  }

  protected async toggleStatus(user: UserResponse): Promise<void> {
    this.notice.set(null);
    const enable = user.status !== 'Active';
    const confirmed = await confirmAction(this.dialog, {
      title: enable ? `¿Habilitar a ${user.fullName}?` : `¿Deshabilitar a ${user.fullName}?`,
      message: enable
        ? 'Podrá volver a entrar al panel con su contraseña.'
        : 'No podrá volver a entrar al panel y su sesión abierta terminará en unos minutos (como máximo 15). Puede volver a habilitarlo cuando quiera.',
      confirmLabel: enable ? 'Habilitar' : 'Deshabilitar',
      busyLabel: 'Guardando…',
      tone: enable ? 'primary' : 'danger',
      reload: () => this.reloadAfterConflict(),
      action: () =>
        firstValueFrom(
          this.usersService.updateUser({
            id: user.id,
            body: {
              fullName: user.fullName,
              role: user.role,
              status: enable ? 'Active' : 'Disabled',
              version: user.version,
            },
          }),
        ),
    });
    if (confirmed) {
      this.usersResource.reload();
      this.notice.set(
        enable ? `${user.fullName} fue habilitado.` : `${user.fullName} fue deshabilitado.`,
      );
    }
  }

  protected async resetAccess(user: UserResponse): Promise<void> {
    this.notice.set(null);
    let temporaryPassword: string | null = null;
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Restablecer el acceso de ${user.fullName}?`,
      message:
        'Se generará una contraseña temporal, se borrarán su verificación en dos pasos y sus códigos de recuperación, y sus sesiones abiertas terminarán en unos minutos (como máximo 15). Al entrar deberá cambiar la contraseña y configurar de nuevo la verificación en dos pasos.',
      confirmLabel: 'Restablecer acceso',
      busyLabel: 'Restableciendo…',
      tone: 'danger',
      action: async () => {
        temporaryPassword = (
          await firstValueFrom(this.usersService.resetUserAccess({ id: user.id }))
        ).temporaryPassword;
      },
    });
    if (!confirmed || temporaryPassword === null) {
      return;
    }
    this.usersResource.reload();
    await showTemporaryPassword(this.dialog, {
      title: 'Acceso restablecido',
      fullName: user.fullName,
      email: user.email,
      password: temporaryPassword,
    });
    this.notice.set(`Acceso de ${user.fullName} restablecido.`);
  }
}
