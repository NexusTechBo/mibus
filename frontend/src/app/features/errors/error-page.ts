import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-error-page',
  imports: [RouterLink],
  template: `
    <main
      class="flex min-h-dvh flex-col items-center justify-center gap-4 bg-background p-6 text-center"
    >
      <p class="font-display text-5xl font-bold text-primary">{{ code() }}</p>
      <h1 class="text-2xl font-bold">{{ heading() }}</h1>
      <p class="max-w-md text-muted">{{ description() }}</p>
      <a routerLink="/" class="btn btn-primary">Volver al inicio</a>
    </main>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ErrorPage {
  readonly code = input.required<string>();
  readonly heading = input.required<string>();
  readonly description = input.required<string>();
}
