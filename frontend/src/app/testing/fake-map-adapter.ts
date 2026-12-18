import { DrawOptions } from '../shared/map/drawing';
import { LngLat } from '../shared/map/geojson';
import { MapAdapter } from '../shared/map/map-adapter';
import { FakeDrawController } from './fake-draw-controller';

export class FakeMapAdapter implements MapAdapter {
  readonly sources = new Map<string, unknown>();
  readonly sourceUpdates: string[] = [];
  readonly layers: string[] = [];
  readonly layerSpecs = new Map<string, Record<string, unknown>>();
  readonly clickHandlers = new Map<string, (properties: Record<string, unknown>) => void>();
  readonly mapClickHandlers = new Set<(position: LngLat) => void>();
  readonly fitted: unknown[] = [];
  readonly drawings: FakeDrawController[] = [];
  destroyed = false;

  get drawing(): FakeDrawController | undefined {
    return this.drawings.at(-1);
  }

  setSource(id: string, data: unknown): void {
    this.sources.set(id, data);
    this.sourceUpdates.push(id);
  }
  addLayer(layer: { id: string }): void {
    this.layers.push(layer.id);
    this.layerSpecs.set(layer.id, layer as Record<string, unknown>);
  }
  onFeatureClick(layerId: string, handler: (properties: Record<string, unknown>) => void): void {
    this.clickHandlers.set(layerId, handler);
  }
  onMapClick(handler: (position: LngLat) => void): () => void {
    this.mapClickHandlers.add(handler);
    return () => {
      this.mapClickHandlers.delete(handler);
    };
  }
  fitBounds(bounds: unknown): void {
    this.fitted.push(bounds);
  }
  resize(): void {}
  startDrawing(options: DrawOptions): Promise<FakeDrawController> {
    const controller = new FakeDrawController(options);
    this.drawings.push(controller);
    return Promise.resolve(controller);
  }
  destroy(): void {
    this.destroyed = true;
  }
  click(layerId: string, properties: Record<string, unknown>): void {
    this.clickHandlers.get(layerId)?.(properties);
  }
  clickMap(position: LngLat): void {
    for (const handler of [...this.mapClickHandlers]) {
      handler(position);
    }
  }
}
