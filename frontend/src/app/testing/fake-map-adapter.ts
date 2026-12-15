import { MapAdapter } from '../shared/map/map-adapter';

export class FakeMapAdapter implements MapAdapter {
  readonly sources = new Map<string, unknown>();
  readonly sourceUpdates: string[] = [];
  readonly layers: string[] = [];
  readonly clickHandlers = new Map<string, (properties: Record<string, unknown>) => void>();
  readonly fitted: unknown[] = [];
  destroyed = false;

  setSource(id: string, data: unknown): void {
    this.sources.set(id, data);
    this.sourceUpdates.push(id);
  }
  addLayer(layer: { id: string }): void {
    this.layers.push(layer.id);
  }
  onFeatureClick(layerId: string, handler: (properties: Record<string, unknown>) => void): void {
    this.clickHandlers.set(layerId, handler);
  }
  fitBounds(bounds: unknown): void {
    this.fitted.push(bounds);
  }
  resize(): void {}
  destroy(): void {
    this.destroyed = true;
  }
  click(layerId: string, properties: Record<string, unknown>): void {
    this.clickHandlers.get(layerId)?.(properties);
  }
}
