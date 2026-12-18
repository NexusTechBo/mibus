import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { BreakpointObserver } from '@angular/cdk/layout';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AlertSummaryStore } from '../alerts/alert-summary.store';
import { SessionStore } from '../auth/session.store';
import { Icon } from '../../shared/ui/icon';
import { LineSelector } from './line-selector';
import { sectionsFor } from './navigation';
import { UserMenu } from './user-menu';

const DESKTOP_QUERY = '(min-width: 1024px)';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon, LineSelector, UserMenu],
  templateUrl: './shell.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'closeMenuFromKeyboard($event)' },
})
export class Shell {
  protected readonly session = inject(SessionStore);
  protected readonly alertSummary = inject(AlertSummaryStore);
  private readonly menuButton = viewChild<ElementRef<HTMLButtonElement>>('menuButton');

  protected readonly menuOpen = signal(false);
  protected readonly isDesktop = toSignal(
    inject(BreakpointObserver)
      .observe(DESKTOP_QUERY)
      .pipe(map((state) => state.matches)),
    { initialValue: true },
  );
  protected readonly sidebarHidden = computed(() => !this.isDesktop() && !this.menuOpen());
  protected readonly sections = computed(() => sectionsFor(this.session.role()));
  protected readonly areaLabel = computed(() =>
    this.session.isTenantStaff() ? (this.session.tenant()?.name ?? 'Central') : 'Plataforma',
  );

  protected readonly pendingAlertsLabel = computed(() => {
    const count = this.alertSummary.pendingCount();
    return count === 1 ? '1 alerta sin atender' : `${count} alertas sin atender`;
  });

  constructor() {
    const subscription = inject(Router)
      .events.pipe(filter((event) => event instanceof NavigationEnd))
      .subscribe(() => this.menuOpen.set(false));
    effect(() => {
      const tenantId = this.session.isTenantStaff() ? (this.session.tenant()?.id ?? null) : null;
      untracked(() => this.alertSummary.watch(tenantId));
    });
    inject(DestroyRef).onDestroy(() => {
      subscription.unsubscribe();
      this.alertSummary.watch(null);
    });
  }

  protected toggleMenu(): void {
    this.menuOpen.update((open) => !open);
  }

  protected closeMenu(): void {
    this.menuOpen.set(false);
  }

  protected closeMenuFromKeyboard(event: Event): void {
    if (event.defaultPrevented) {
      return;
    }
    if (this.menuOpen() && !this.isDesktop()) {
      this.menuOpen.set(false);
      this.menuButton()?.nativeElement.focus();
    }
  }
}
