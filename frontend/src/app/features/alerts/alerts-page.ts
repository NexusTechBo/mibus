import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-alerts-page',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <div class="flex flex-col gap-5">
      <header class="flex flex-col gap-3">
        <h1 class="text-[28px] font-bold tracking-tight">Alertas</h1>
        <nav aria-label="Secciones de las alertas" class="-mx-1 overflow-x-auto">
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
export class AlertsPage {
  protected readonly tabs = [
    { path: 'activas', label: 'Activas' },
    { path: 'historial', label: 'Historial' },
  ];
}
