import { ChangeDetectionStrategy, Component, computed, inject, output } from '@angular/core';
import { Router } from '@angular/router';
import { Menu, MenuItem, MenuTrigger } from '@angular/aria/menu';
import { ROLE_LABELS } from '../auth/roles';
import { SessionStore } from '../auth/session.store';
import { Icon } from '../../shared/ui/icon';

type UserMenuAction = 'account' | 'logout';

@Component({
  selector: 'app-user-menu',
  imports: [Menu, MenuItem, MenuTrigger, Icon],
  template: `
    @if (session.user(); as user) {
      <div class="relative">
        <button
          type="button"
          ngMenuTrigger
          [menu]="menu"
          class="flex w-full items-center gap-3 rounded-button px-2 py-2 text-left hover:bg-sidebar-card aria-expanded:bg-sidebar-card"
        >
          <span
            aria-hidden="true"
            class="flex size-9 shrink-0 items-center justify-center rounded-full bg-sidebar-active text-sm font-semibold text-white"
            >{{ initials() }}</span
          >
          <span class="flex min-w-0 grow flex-col">
            <span class="truncate text-sm font-semibold text-white">{{ user.fullName }}</span>
            <span class="truncate text-xs text-sidebar-muted">{{ roleLabel() }}</span>
          </span>
          <span class="sr-only">Opciones de la cuenta</span>
          <app-icon name="chevronDown" [size]="18" class="text-sidebar-muted" />
        </button>

        <div
          ngMenu
          #menu="ngMenu"
          aria-label="Opciones de la cuenta"
          class="absolute inset-x-0 bottom-full z-20 mb-2 flex flex-col gap-0.5 rounded-button border border-border bg-surface p-1 text-ink shadow-lg data-[visible=false]:hidden"
          (itemSelected)="onSelected($event)"
        >
          <div
            ngMenuItem
            value="account"
            class="flex min-h-11 cursor-pointer items-center gap-2 rounded-pill px-3 text-sm outline-none data-[active=true]:bg-background"
          >
            <app-icon name="user" [size]="18" />
            Mi cuenta
          </div>
          <div
            ngMenuItem
            value="logout"
            class="flex min-h-11 cursor-pointer items-center gap-2 rounded-pill px-3 text-sm text-danger outline-none data-[active=true]:bg-danger-bg"
          >
            <app-icon name="logout" [size]="18" />
            Cerrar sesión
          </div>
        </div>
      </div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserMenu {
  protected readonly session = inject(SessionStore);
  private readonly router = inject(Router);
  readonly navigated = output();

  protected readonly roleLabel = computed(() => {
    const role = this.session.role();
    return role ? ROLE_LABELS[role] : '';
  });

  protected readonly initials = computed(() =>
    (this.session.user()?.fullName ?? '')
      .split(/\s+/)
      .filter((part) => part.length > 0)
      .slice(0, 2)
      .map((part) => part.charAt(0).toUpperCase())
      .join(''),
  );

  protected onSelected(action: UserMenuAction | undefined): void {
    if (action === 'account') {
      void this.router.navigateByUrl('/cuenta');
      this.navigated.emit();
    } else if (action === 'logout') {
      void this.session.logout();
    }
  }
}
