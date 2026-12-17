import type { Map as MapLibreMap } from 'maplibre-gl';
import { Subject } from 'rxjs';
import {
  GeoJSONStoreFeatures,
  TerraDraw,
  TerraDrawLineStringMode,
  TerraDrawPointMode,
  TerraDrawPolygonMode,
  TerraDrawRenderMode,
  TerraDrawSelectMode,
  ValidateNotSelfIntersecting,
} from 'terra-draw';
import { TerraDrawMapLibreGLAdapter } from 'terra-draw-maplibre-gl-adapter';
import {
  DRAW_COORDINATE_PRECISION,
  DRAW_MODE_NAMES,
  DrawController,
  DrawGeometry,
  DrawMode,
  DrawOptions,
  geometriesFromSnapshot,
  HIGHLIGHT_MODE,
  SNAP_TARGET_MODE,
  storeFeatures,
} from './drawing';
import { LngLat } from './geojson';

const EDIT_COLOR = '#0E6B55';
const EDIT_DARK_COLOR = '#0A4F3F';
const SNAP_COLOR = '#2563EB';
const HIGHLIGHT_COLOR = '#D9443A';
const WHITE = '#FFFFFF';

const EDITABLE_MODE_NAMES = new Set([
  DRAW_MODE_NAMES.polygon,
  DRAW_MODE_NAMES.line,
  DRAW_MODE_NAMES.point,
]);

const snapToTargets = {
  toFeature: {
    filter: (feature: { properties: Record<string, unknown> | null }) =>
      feature.properties?.['mode'] === SNAP_TARGET_MODE,
    toLine: true,
    toCoordinate: true,
  },
};

const editableCoordinates = {
  draggable: true,
  midpoints: true,
  deletable: true,
  snappable: snapToTargets,
};

function notSelfIntersecting(feature: GeoJSONStoreFeatures, context: { updateType: string }) {
  return context.updateType === 'provisional'
    ? { valid: true }
    : ValidateNotSelfIntersecting(feature);
}

function createModes() {
  return [
    new TerraDrawPolygonMode({
      snapping: snapToTargets,
      validation: notSelfIntersecting,
      styles: {
        fillColor: EDIT_COLOR,
        fillOpacity: 0.2,
        outlineColor: EDIT_COLOR,
        outlineWidth: 2,
        closingPointColor: WHITE,
        closingPointOutlineColor: EDIT_DARK_COLOR,
        snappingPointColor: SNAP_COLOR,
        snappingPointOutlineColor: WHITE,
      },
    }),
    new TerraDrawLineStringMode({
      snapping: snapToTargets,
      styles: {
        lineStringColor: EDIT_COLOR,
        lineStringWidth: 4,
        snappingPointColor: SNAP_COLOR,
        snappingPointOutlineColor: WHITE,
      },
    }),
    new TerraDrawPointMode({
      styles: { pointColor: EDIT_COLOR, pointOutlineColor: WHITE, pointWidth: 6 },
    }),
    new TerraDrawSelectMode({
      keyEvents: { deselect: 'Escape', delete: null, rotate: null, scale: null },
      flags: {
        [DRAW_MODE_NAMES.polygon]: {
          feature: {
            draggable: false,
            validation: notSelfIntersecting,
            coordinates: editableCoordinates,
          },
        },
        [DRAW_MODE_NAMES.line]: {
          feature: { draggable: false, coordinates: editableCoordinates },
        },
        [DRAW_MODE_NAMES.point]: { feature: { draggable: true } },
      },
      styles: {
        selectedPolygonColor: EDIT_COLOR,
        selectedPolygonFillOpacity: 0.2,
        selectedPolygonOutlineColor: EDIT_DARK_COLOR,
        selectedPolygonOutlineWidth: 3,
        selectedLineStringColor: EDIT_DARK_COLOR,
        selectedLineStringWidth: 4,
        selectionPointColor: WHITE,
        selectionPointOutlineColor: EDIT_DARK_COLOR,
        selectionPointWidth: 5,
        selectionPointOutlineWidth: 2,
        midPointColor: EDIT_COLOR,
        midPointOutlineColor: WHITE,
      },
    }),
    new TerraDrawRenderMode({
      modeName: SNAP_TARGET_MODE,
      styles: {
        polygonFillColor: WHITE,
        polygonFillOpacity: 0,
        polygonOutlineColor: WHITE,
        polygonOutlineWidth: 0,
        lineStringColor: WHITE,
        lineStringOpacity: 0,
        pointColor: WHITE,
        pointOpacity: 0,
      },
    }),
    new TerraDrawRenderMode({
      modeName: HIGHLIGHT_MODE,
      styles: {
        pointColor: HIGHLIGHT_COLOR,
        pointWidth: 9,
        pointOutlineColor: WHITE,
        pointOutlineWidth: 3,
        zIndex: 100,
      },
    }),
  ];
}

class TerraDrawController implements DrawController {
  private readonly changeSubject = new Subject<DrawGeometry[]>();
  readonly changes = this.changeSubject.asObservable();
  private lastEmitted = '[]';
  private quiet = false;
  private emitScheduled = false;
  private destroyed = false;

  constructor(private readonly draw: TerraDraw) {
    draw.on('finish', () => this.scheduleEmit());
    draw.on('change', (_ids, type) => {
      if (type === 'delete') {
        this.scheduleEmit();
      }
    });
  }

  setMode(mode: DrawMode): void {
    this.applyMode(DRAW_MODE_NAMES[mode]);
  }

  load(geometries: readonly DrawGeometry[]): boolean {
    return this.silently(() => {
      const previousMode = this.draw.getMode();
      this.draw.setMode(DRAW_MODE_NAMES.static);
      this.removeWhere((mode) => EDITABLE_MODE_NAMES.has(mode));
      const results = this.draw.addFeatures(storeFeatures(geometries));
      this.lastEmitted = JSON.stringify(this.snapshot());
      this.applyMode(previousMode);
      return results.every((result) => result.valid);
    });
  }

  snapshot(): DrawGeometry[] {
    return geometriesFromSnapshot(this.draw.getSnapshot());
  }

  highlight(position: LngLat | null): void {
    this.silently(() => {
      this.removeWhere((mode) => mode === HIGHLIGHT_MODE);
      if (position) {
        this.draw.addFeatures(
          storeFeatures([{ type: 'Point', coordinates: position }], HIGHLIGHT_MODE),
        );
      }
    });
  }

  destroy(): void {
    this.destroyed = true;
    this.changeSubject.complete();
    if (this.draw.enabled) {
      this.draw.stop();
    }
  }

  private applyMode(modeName: string): void {
    this.draw.setMode(modeName);
    if (modeName === DRAW_MODE_NAMES.select) {
      const [id] = this.idsWhere((featureMode) => EDITABLE_MODE_NAMES.has(featureMode));
      if (id !== undefined) {
        this.draw.selectFeature(id);
      }
    }
  }

  private scheduleEmit(): void {
    if (this.quiet || this.emitScheduled) {
      return;
    }
    this.emitScheduled = true;
    queueMicrotask(() => {
      this.emitScheduled = false;
      this.emit();
    });
  }

  private emit(): void {
    if (this.quiet || this.destroyed) {
      return;
    }
    const geometries = this.snapshot();
    const serialized = JSON.stringify(geometries);
    if (serialized !== this.lastEmitted) {
      this.lastEmitted = serialized;
      this.changeSubject.next(geometries);
    }
  }

  private silently<T>(work: () => T): T {
    this.quiet = true;
    try {
      return work();
    } finally {
      this.quiet = false;
    }
  }

  private idsWhere(matches: (mode: string) => boolean) {
    return this.draw
      .getSnapshot()
      .filter((feature) => matches(String(feature.properties['mode'])))
      .map((feature) => feature.id)
      .filter((id): id is string | number => id !== undefined);
  }

  private removeWhere(matches: (mode: string) => boolean): void {
    const ids = this.idsWhere(matches);
    if (ids.length > 0) {
      this.draw.removeFeatures(ids);
    }
  }
}

export function createTerraDrawController(map: MapLibreMap, options: DrawOptions): DrawController {
  const draw = new TerraDraw({
    adapter: new TerraDrawMapLibreGLAdapter({
      map,
      coordinatePrecision: DRAW_COORDINATE_PRECISION,
    }),
    modes: createModes(),
  });
  draw.start();
  if (options.snapTargets && options.snapTargets.length > 0) {
    draw.addFeatures(storeFeatures(options.snapTargets, SNAP_TARGET_MODE));
  }
  return new TerraDrawController(draw);
}
