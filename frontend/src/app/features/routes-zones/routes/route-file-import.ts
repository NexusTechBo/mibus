import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import {
  GEO_FILE_ACCEPT,
  GeoCandidate,
  GeoFileError,
  readGeoFile,
} from '../../../shared/geo/geo-files';
import { simplifyLine } from '../../../shared/geo/geo-measure';
import { LngLat } from '../../../shared/map/geojson';
import { MAX_ROUTE_VERTICES } from './route-edit-model';

export interface ImportedLine {
  coordinates: LngLat[];
  warnings: string[];
}

export const SIMPLIFY_TOLERANCES_M = [2, 5, 10, 20, 50];

export function fitVertexLimit(
  name: string,
  coordinates: readonly LngLat[],
): { coordinates: LngLat[]; warning: string | null } {
  if (coordinates.length <= MAX_ROUTE_VERTICES) {
    return { coordinates: [...coordinates], warning: null };
  }
  for (const tolerance of SIMPLIFY_TOLERANCES_M) {
    const simplified = simplifyLine(coordinates, tolerance);
    if (simplified.length <= MAX_ROUTE_VERTICES) {
      return {
        coordinates: simplified,
        warning: `«${name}» tenía ${coordinates.length} puntos: se simplificó a ${simplified.length} (tolerancia de ${tolerance} m). Revise el recorrido antes de guardarlo.`,
      };
    }
  }
  return {
    coordinates: [...coordinates],
    warning: null,
  };
}

@Component({
  selector: 'app-route-file-import',
  template: `
    <div class="flex flex-col gap-2">
      <button
        type="button"
        class="btn btn-secondary btn-sm self-start"
        [disabled]="disabled() || reading()"
        (click)="fileInput.click()"
      >
        {{ reading() ? 'Leyendo el archivo…' : label() }}
      </button>
      <input
        #fileInput
        type="file"
        class="sr-only"
        tabindex="-1"
        aria-label="Archivo GPX, KML o GeoJSON del recorrido"
        [accept]="accept"
        (change)="onFile($event)"
      />

      @if (candidates().length > 1) {
        <fieldset class="flex flex-col gap-2 rounded-control border border-border p-3">
          <legend class="px-1 text-sm font-semibold">
            El archivo tiene {{ candidates().length }} recorridos: elija uno
          </legend>
          <ul class="flex max-h-72 flex-col gap-1 overflow-y-auto">
            @for (candidate of candidates(); track $index) {
              <li class="flex items-center justify-between gap-2 text-sm">
                <span class="min-w-0 truncate"
                  >{{ candidate.name }} ({{ candidate.coordinates.length }} puntos)</span
                >
                <button
                  type="button"
                  class="btn btn-secondary btn-sm shrink-0"
                  [attr.aria-label]="'Usar «' + candidate.name + '»'"
                  (click)="useCandidate(candidate)"
                >
                  Usar
                </button>
              </li>
            }
          </ul>
          <button type="button" class="btn-link self-start" (click)="candidates.set([])">
            Cancelar la importación
          </button>
        </fieldset>
      }

      <div aria-live="polite">
        @if (error(); as message) {
          <p class="alert-danger" role="alert" data-testid="import-error">{{ message }}</p>
        }
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RouteFileImport {
  readonly disabled = input(false);
  readonly label = input('Importar archivo');
  readonly imported = output<ImportedLine>();

  protected readonly accept = GEO_FILE_ACCEPT.line;
  protected readonly reading = signal(false);
  protected readonly candidates = signal<GeoCandidate[]>([]);
  protected readonly error = signal<string | null>(null);
  private warnings: string[] = [];

  protected async onFile(event: Event): Promise<void> {
    const fileInput = event.target as HTMLInputElement;
    const file = fileInput.files?.[0];
    fileInput.value = '';
    if (!file) {
      return;
    }
    this.reading.set(true);
    this.candidates.set([]);
    this.error.set(null);
    try {
      const result = await readGeoFile(file, { kinds: ['line'] });
      this.warnings = result.warnings;
      if (result.candidates.length === 1) {
        this.useCandidate(result.candidates[0]);
      } else {
        this.candidates.set(result.candidates);
      }
    } catch (error) {
      this.error.set(
        error instanceof GeoFileError
          ? error.message
          : 'No se pudo leer el archivo. Revise que sea un GPX, KML o GeoJSON e intente de nuevo.',
      );
    } finally {
      this.reading.set(false);
    }
  }

  protected useCandidate(candidate: GeoCandidate): void {
    this.candidates.set([]);
    this.error.set(null);
    const fitted = fitVertexLimit(candidate.name, candidate.coordinates);
    if (fitted.coordinates.length > MAX_ROUTE_VERTICES) {
      this.error.set(
        `«${candidate.name}» tiene ${candidate.coordinates.length} puntos y no se pudo simplificar a ${MAX_ROUTE_VERTICES} o menos. Simplifíquelo antes de importarlo.`,
      );
      return;
    }
    this.imported.emit({
      coordinates: fitted.coordinates,
      warnings: [...this.warnings, ...(fitted.warning ? [fitted.warning] : [])],
    });
  }
}
