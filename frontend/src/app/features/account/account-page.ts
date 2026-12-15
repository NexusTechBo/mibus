import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Tab, TabContent, TabList, TabPanel, Tabs } from '@angular/aria/tabs';
import { ROLE_LABELS } from '../../core/auth/roles';
import { SessionStore } from '../../core/auth/session.store';
import { LaPazPipe } from '../../shared/format/format.pipes';
import { ChangePasswordForm } from './change-password-form';
import { RecoveryCodesPanel } from './recovery-codes-panel';

@Component({
  selector: 'app-account-page',
  imports: [
    Tabs,
    TabList,
    Tab,
    TabPanel,
    TabContent,
    ChangePasswordForm,
    RecoveryCodesPanel,
    LaPazPipe,
  ],
  template: `
    <div class="flex flex-col gap-5">
      <header class="flex flex-col gap-1">
        <h1 class="text-[28px] font-bold tracking-tight">Mi cuenta</h1>
        @if (session.user(); as user) {
          <p class="text-sm text-muted">
            {{ user.fullName }} · {{ user.email }} · {{ roleLabel() }}
            @if (user.tenant; as tenant) {
              · {{ tenant.name }}
            }
          </p>
          <p class="text-xs text-muted">
            La sesión se renueva sola mientras el panel esté abierto. Vence:
            {{ session.sessionExpiresAt() | laPaz }}
          </p>
        }
      </header>

      <div ngTabs class="card flex flex-col">
        <ul
          ngTabList
          selectedTab="password"
          aria-label="Opciones de la cuenta"
          class="flex gap-1 border-b border-divider px-3 pt-3"
        >
          <li
            ngTab
            value="password"
            class="-mb-px cursor-pointer border-b-2 border-transparent px-3 py-2.5 text-sm font-medium text-label aria-selected:border-primary aria-selected:font-semibold aria-selected:text-ink"
          >
            Contraseña
          </li>
          <li
            ngTab
            value="recovery"
            class="-mb-px cursor-pointer border-b-2 border-transparent px-3 py-2.5 text-sm font-medium text-label aria-selected:border-primary aria-selected:font-semibold aria-selected:text-ink"
          >
            Códigos de recuperación
          </li>
        </ul>
        <div ngTabPanel value="password" class="p-5 inert:hidden">
          <ng-template ngTabContent>
            <app-change-password-form />
          </ng-template>
        </div>
        <div ngTabPanel value="recovery" [preserveContent]="true" class="p-5 inert:hidden">
          <ng-template ngTabContent>
            <app-recovery-codes-panel />
          </ng-template>
        </div>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccountPage {
  protected readonly session = inject(SessionStore);
  protected readonly roleLabel = computed(() => {
    const role = this.session.role();
    return role ? ROLE_LABELS[role] : '';
  });
}
