import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { SessionStore } from '../../core/auth/session.store';

@Component({
  selector: 'app-settings-page',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <div class="flex flex-col gap-5">
      <header class="flex flex-col gap-3">
        <h1 class="text-[28px] font-bold tracking-tight">Configuración</h1>
        @if (session.tenant(); as tenant) {
          <section class="card flex flex-col gap-2 p-4" aria-labelledby="central-titulo">
            <h2 id="central-titulo" class="text-sm font-semibold text-muted">Central</h2>
            <dl class="grid gap-x-6 gap-y-1 text-sm sm:grid-cols-[auto_1fr]">
              <dt class="text-muted">Nombre</dt>
              <dd class="font-semibold">{{ tenant.name }}</dd>
              <dt class="text-muted">Identificador</dt>
              <dd class="font-mono">{{ tenant.slug }}</dd>
            </dl>
            <p class="text-[13px] text-muted">
              Para cambiar el nombre, contacte al administrador de la plataforma.
            </p>
          </section>
        }
        <nav aria-label="Secciones de la configuración" class="-mx-1 overflow-x-auto">
          <ul class="flex min-w-max gap-1 border-b border-divider px-1">
            @for (tab of tabs; track tab.path) {
              <li>
                <a
                  class="-mb-px inline-flex min-h-11 items-center border-b-2 border-transparent px-3 text-sm font-medium text-label hover:text-ink"
                  [routerLink]="tab.path"
                  routerLinkActive="border-primary! font-semibold text-ink!"
                  ariaCurrentWhenActive="page"
                  >{{ tab.label }}</a
                >
              </li>
            }
          </ul>
        </nav>
      </header>
      <router-outlet />
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage {
  protected readonly session = inject(SessionStore);
  protected readonly tabs = [
    { path: 'primeros-pasos', label: 'Primeros pasos' },
    { path: 'lineas', label: 'Líneas' },
    { path: 'usuarios', label: 'Usuarios' },
    { path: 'alertas', label: 'Alertas' },
  ];
}
