import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Direction } from '../../../api/models/direction';
import { RouteResponse } from '../../../api/models/route-response';
import { ImportedLine, RouteFileImport } from './route-file-import';
import { RouteLandmarkDraft, reversedRoute, routeLandmarks, routeLine } from './route-edit-model';
import { DIRECTION_NAMES, oppositeDirection } from './route-labels';
import { LngLat } from '../../../shared/map/geojson';

export interface RouteStart {
  coordinates: LngLat[] | null;
  landmarks: RouteLandmarkDraft[];
  warnings: string[];
}

@Component({
  selector: 'app-new-route-start',
  imports: [RouteFileImport],
  template: `
    <section class="flex flex-col gap-4 p-4" aria-labelledby="empezar-recorrido">
      <div class="flex flex-col gap-1">
        <h2 id="empezar-recorrido" class="text-lg font-bold">Nuevo recorrido de la {{ name() }}</h2>
        <p class="text-sm text-muted">Elija cómo empezar. Después podrá ajustarlo en el mapa.</p>
      </div>
      <ul class="flex flex-col gap-3">
        <li class="flex flex-col gap-1 rounded-control border border-border p-3">
          <button type="button" class="btn btn-primary btn-sm self-start" (click)="draw()">
            Dibujar en el mapa
          </button>
          <p class="text-[13px] text-muted">
            Marque el recorrido punto por punto siguiendo las calles.
          </p>
        </li>
        <li class="flex flex-col gap-1 rounded-control border border-border p-3">
          <app-route-file-import label="Importar archivo" (imported)="onImported($event)" />
          <p class="text-[13px] text-muted">
            GPX (por ejemplo, grabado con el celular), KML de Google Earth o GeoJSON.
          </p>
        </li>
        @if (opposite(); as route) {
          <li class="flex flex-col gap-1 rounded-control border border-border p-3">
            <button type="button" class="btn btn-secondary btn-sm self-start" (click)="reverse()">
              Empezar desde la {{ oppositeName() }} invertida
            </button>
            <p class="text-[13px] text-muted">
              Copia el recorrido de la {{ oppositeName() }} (versión {{ route.version }}) en sentido
              contrario, con sus puntos de referencia. Sirve cuando la ida y la vuelta van por las
              mismas calles.
            </p>
          </li>
        }
      </ul>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NewRouteStart {
  readonly direction = input.required<Direction>();
  readonly opposite = input<RouteResponse | null>(null);
  readonly started = output<RouteStart>();

  protected readonly name = computed(() => DIRECTION_NAMES[this.direction()]);
  protected readonly oppositeName = computed(
    () => DIRECTION_NAMES[oppositeDirection(this.direction())],
  );

  protected draw(): void {
    this.started.emit({ coordinates: null, landmarks: [], warnings: [] });
  }

  protected onImported(line: ImportedLine): void {
    this.started.emit({ coordinates: line.coordinates, landmarks: [], warnings: line.warnings });
  }

  protected reverse(): void {
    const route = this.opposite();
    if (!route) {
      return;
    }
    const reversed = reversedRoute(routeLine(route), routeLandmarks(route));
    this.started.emit({
      coordinates: reversed.line,
      landmarks: reversed.landmarks,
      warnings: [],
    });
  }
}
