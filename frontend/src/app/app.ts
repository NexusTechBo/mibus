import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  templateUrl: './app.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly title = 'MiBus · Panel';
  /** Mientras no haya una ruta activa se muestra el marcador de posición del panel. */
  protected readonly routed = signal(false);
}
