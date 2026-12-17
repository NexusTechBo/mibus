import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-route-editor-placeholder',
  imports: [RouterLink],
  template: `
    <section class="card flex flex-col items-start gap-2 p-5">
      <h2 class="text-lg font-bold">Recorridos</h2>
      <p class="text-sm text-muted">
        El editor de los recorridos de ida y vuelta, sus puntos de referencia y versiones llega en
        la próxima versión del panel.
      </p>
      <a routerLink="../zonas" class="btn-link">Ir a las zonas tarifarias</a>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RouteEditorPlaceholder {}
