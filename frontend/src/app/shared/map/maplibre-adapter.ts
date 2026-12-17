import {
  AttributionControl,
  GeoJSONSource,
  Map as MapLibreMap,
  type MapMouseEvent,
  NavigationControl,
  setWorkerUrl,
} from 'maplibre-gl';
import mapStyles from '../../../../node_modules/maplibre-gl/dist/maplibre-gl.css' with {
  loader: 'text',
};
import workerSource from '../../../../node_modules/maplibre-gl/dist/maplibre-gl-worker.mjs' with {
  loader: 'text',
};
import { DrawController, DrawOptions } from './drawing';
import { Bounds, FeatureCollection, LngLat } from './geojson';
import { MapAdapter, MapLayer, MapViewOptions } from './map-adapter';
import { MAP_STYLE_URL, MAX_ZOOM, MIN_ZOOM } from './map-style';

type GeoJsonData = Parameters<GeoJSONSource['setData']>[0];

const STYLE_ELEMENT_ID = 'maplibre-gl-styles';
let assetsReady = false;

function prepareAssets(): void {
  if (assetsReady) {
    return;
  }
  if (!document.getElementById(STYLE_ELEMENT_ID)) {
    const style = document.createElement('style');
    style.id = STYLE_ELEMENT_ID;
    style.textContent = mapStyles;
    document.head.appendChild(style);
  }
  setWorkerUrl(URL.createObjectURL(new Blob([workerSource], { type: 'text/javascript' })));
  assetsReady = true;
}

class MapLibreAdapter implements MapAdapter {
  constructor(private readonly map: MapLibreMap) {}

  setSource(id: string, data: FeatureCollection): void {
    const source = this.map.getSource<GeoJSONSource>(id);
    if (source) {
      void source.setData(data as GeoJsonData);
    } else {
      this.map.addSource(id, { type: 'geojson', data: data as GeoJsonData });
    }
  }

  addLayer(layer: MapLayer): void {
    this.map.addLayer(layer);
  }

  onFeatureClick(layerId: string, handler: (properties: Record<string, unknown>) => void): void {
    this.map.on('click', layerId, (event) => {
      const feature = event.features?.[0];
      if (feature) {
        handler(feature.properties);
      }
    });
    this.map.on('mouseenter', layerId, () => (this.map.getCanvas().style.cursor = 'pointer'));
    this.map.on('mouseleave', layerId, () => (this.map.getCanvas().style.cursor = ''));
  }

  onMapClick(handler: (position: LngLat) => void): () => void {
    const listener = (event: MapMouseEvent) => handler([event.lngLat.lng, event.lngLat.lat]);
    this.map.on('click', listener);
    return () => {
      this.map.off('click', listener);
    };
  }

  fitBounds(bounds: Bounds, padding: number): void {
    this.map.fitBounds(bounds, { padding, maxZoom: 15, duration: 0 });
  }

  resize(): void {
    this.map.resize();
  }

  startDrawing(options: DrawOptions): Promise<DrawController> {
    return import('./terra-draw-controller').then((module) =>
      module.createTerraDrawController(this.map, options),
    );
  }

  destroy(): void {
    this.map.remove();
  }
}

export function createMapLibreAdapter(
  container: HTMLElement,
  options: MapViewOptions,
): Promise<MapAdapter> {
  prepareAssets();
  const map = new MapLibreMap({
    container,
    style: MAP_STYLE_URL,
    center: options.center,
    zoom: options.zoom,
    minZoom: MIN_ZOOM,
    maxZoom: MAX_ZOOM,
    attributionControl: false,
    dragRotate: false,
    pitchWithRotate: false,
  });
  map.touchZoomRotate.disableRotation();
  map.addControl(new AttributionControl({ compact: false }), 'bottom-right');
  map.addControl(new NavigationControl({ showCompass: false }), 'top-right');
  return new Promise((resolve, reject) => {
    let styleLoaded = false;
    map.once('styledata', () => (styleLoaded = true));
    map.once('load', () => resolve(new MapLibreAdapter(map)));
    map.on('error', (event) => {
      if (!styleLoaded) {
        map.remove();
        reject(event.error);
      }
    });
  });
}
