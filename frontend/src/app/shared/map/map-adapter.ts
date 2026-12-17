import { InjectionToken } from '@angular/core';
import type { AddLayerObject } from 'maplibre-gl';
import { DrawController, DrawOptions } from './drawing';
import { Bounds, FeatureCollection, LngLat } from './geojson';

export type MapLayer = AddLayerObject;

export interface MapViewOptions {
  center: LngLat;
  zoom: number;
}

export interface MapAdapter {
  setSource(id: string, data: FeatureCollection): void;
  addLayer(layer: MapLayer): void;
  onFeatureClick(layerId: string, handler: (properties: Record<string, unknown>) => void): void;
  onMapClick(handler: (position: LngLat) => void): () => void;
  fitBounds(bounds: Bounds, padding: number): void;
  resize(): void;
  startDrawing(options: DrawOptions): Promise<DrawController>;
  destroy(): void;
}

export type MapAdapterFactory = (
  container: HTMLElement,
  options: MapViewOptions,
) => Promise<MapAdapter>;

export const MAP_ADAPTER_FACTORY = new InjectionToken<MapAdapterFactory>('MAP_ADAPTER_FACTORY', {
  providedIn: 'root',
  factory: () => (container, options) =>
    import('./maplibre-adapter').then((module) => module.createMapLibreAdapter(container, options)),
});
