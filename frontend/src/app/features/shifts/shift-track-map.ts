import { ChangeDetectionStrategy, Component, effect, input, signal } from '@angular/core';
import { LineStringGeometry } from '../../api/models/line-string-geometry';
import { boundsOf, EMPTY_COLLECTION, featureCollection, LngLat } from '../../shared/map/geojson';
import { MapAdapter } from '../../shared/map/map-adapter';
import { MapView } from '../../shared/map/map-view';

const TRACK_COLOR = '#2563EB';
const FIT_PADDING = 48;

@Component({
  selector: 'app-shift-track-map',
  imports: [MapView],
  template: `<app-map-view class="size-full" [label]="label()" (ready)="adapter.set($event)" />`,
  host: { class: 'block' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShiftTrackMap {
  readonly geometry = input<LineStringGeometry | null>(null);
  readonly label = input.required<string>();
  protected readonly adapter = signal<MapAdapter | null>(null);
  private layerReady = false;

  constructor() {
    effect(() => {
      const adapter = this.adapter();
      const geometry = this.geometry();
      if (!adapter) {
        return;
      }
      if (!this.layerReady) {
        adapter.setSource('track', EMPTY_COLLECTION);
        adapter.addLayer({
          id: 'track',
          type: 'line',
          source: 'track',
          layout: { 'line-cap': 'round', 'line-join': 'round' },
          paint: { 'line-color': TRACK_COLOR, 'line-width': 4, 'line-opacity': 0.85 },
        });
        this.layerReady = true;
      }
      const coordinates = (geometry?.coordinates ?? []).map(([lng, lat]) => [lng, lat] as LngLat);
      adapter.setSource(
        'track',
        coordinates.length > 1
          ? featureCollection([
              {
                type: 'Feature',
                geometry: { type: 'LineString', coordinates },
                properties: {},
              },
            ])
          : EMPTY_COLLECTION,
      );
      const bounds = boundsOf([coordinates]);
      if (bounds && coordinates.length > 1) {
        adapter.fitBounds(bounds, FIT_PADDING);
      }
    });
  }
}
