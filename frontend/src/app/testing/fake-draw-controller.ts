import { Subject } from 'rxjs';
import { DrawController, DrawGeometry, DrawMode, DrawOptions } from '../shared/map/drawing';
import { LngLat } from '../shared/map/geojson';

export class FakeDrawController implements DrawController {
  private readonly changeSubject = new Subject<DrawGeometry[]>();
  readonly changes = this.changeSubject.asObservable();
  readonly modes: DrawMode[] = [];
  readonly loads: DrawGeometry[][] = [];
  readonly highlights: (LngLat | null)[] = [];
  geometries: DrawGeometry[] = [];
  loadResult = true;
  destroyed = false;

  constructor(readonly options: DrawOptions) {}

  get mode(): DrawMode | undefined {
    return this.modes.at(-1);
  }

  get highlighted(): LngLat | null {
    return this.highlights.at(-1) ?? null;
  }

  setMode(mode: DrawMode): void {
    this.modes.push(mode);
  }

  load(geometries: readonly DrawGeometry[]): boolean {
    this.geometries = [...geometries];
    this.loads.push([...geometries]);
    return this.loadResult;
  }

  snapshot(): DrawGeometry[] {
    return [...this.geometries];
  }

  highlight(position: LngLat | null): void {
    this.highlights.push(position);
  }

  destroy(): void {
    this.destroyed = true;
    this.changeSubject.complete();
  }

  emitChange(geometry: DrawGeometry | null): void {
    this.geometries = geometry ? [geometry] : [];
    this.changeSubject.next(this.snapshot());
  }
}
