import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { safeReturnUrl } from '../../core/auth/guards';

@Component({
  selector: 'app-offline-page',
  template: `
    <main
      class="flex min-h-dvh flex-col items-center justify-center gap-4 bg-background p-6 text-center"
    >
      <h1 class="text-2xl font-bold">No se pudo conectar con el servidor</h1>
      <p class="max-w-md text-muted">
        Revise su conexión a internet. Si el problema sigue, el servidor puede estar en
        mantenimiento; intente de nuevo en unos minutos.
      </p>
      <button type="button" class="btn btn-primary" [disabled]="retrying()" (click)="retry()">
        {{ retrying() ? 'Reintentando…' : 'Reintentar' }}
      </button>
    </main>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OfflinePage {
  private readonly router = inject(Router);
  readonly returnUrl = input<string | undefined>();
  protected readonly retrying = signal(false);

  protected async retry(): Promise<void> {
    this.retrying.set(true);
    try {
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()) ?? '/');
    } finally {
      this.retrying.set(false);
    }
  }
}
