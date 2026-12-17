import {
  DRAW_MODE_NAMES,
  geometriesFromSnapshot,
  HIGHLIGHT_MODE,
  SNAP_TARGET_MODE,
  storeFeatures,
} from './drawing';

const RING = [
  [-66.16, -17.4],
  [-66.15, -17.4],
  [-66.15, -17.39],
  [-66.16, -17.4],
];

describe('drawing', () => {
  it('traduce los modos a los de Terra Draw', () => {
    expect(DRAW_MODE_NAMES).toEqual({
      line: 'linestring',
      polygon: 'polygon',
      point: 'point',
      select: 'select',
      static: 'static',
    });
  });

  it('toma del snapshot solo las geometrías editables terminadas', () => {
    const geometries = geometriesFromSnapshot([
      {
        id: 'a',
        type: 'Feature',
        geometry: { type: 'Polygon', coordinates: [RING] },
        properties: { mode: 'polygon' },
      },
      {
        id: 'b',
        geometry: { type: 'Point', coordinates: [-66.16, -17.4] },
        properties: { mode: 'polygon', closingPoint: true },
      },
      {
        id: 'c',
        geometry: { type: 'Point', coordinates: [-66.16, -17.4] },
        properties: { mode: 'select', selectionPoint: true },
      },
      {
        id: 'd',
        geometry: { type: 'Polygon', coordinates: [RING] },
        properties: { mode: SNAP_TARGET_MODE },
      },
      {
        id: 'e',
        geometry: { type: 'Point', coordinates: [-66.16, -17.4] },
        properties: { mode: HIGHLIGHT_MODE },
      },
      {
        id: 'f',
        geometry: { type: 'LineString', coordinates: [RING[0], RING[1]] },
        properties: { mode: 'linestring', currentlyDrawing: true },
      },
      {
        id: 'g',
        geometry: { type: 'LineString', coordinates: [RING[0], RING[1]] },
        properties: { mode: 'linestring' },
      },
      {
        id: 'h',
        geometry: { type: 'Point', coordinates: [-66.1, -17.3] },
        properties: { mode: 'point' },
      },
    ]);
    expect(geometries).toEqual([
      { type: 'Polygon', coordinates: [RING] },
      { type: 'LineString', coordinates: [RING[0], RING[1]] },
      { type: 'Point', coordinates: [-66.1, -17.3] },
    ]);
  });

  it('redondea a 7 decimales, quita la altura y descarta coordenadas inválidas', () => {
    const geometries = geometriesFromSnapshot([
      {
        geometry: { type: 'Point', coordinates: [-66.123456789, -17.987654321, 2550] },
        properties: { mode: 'point' },
      },
      {
        geometry: {
          type: 'Polygon',
          coordinates: [
            [
              [-66.1, -17.4],
              [-66.2, 'x'],
            ],
          ],
        },
        properties: { mode: 'polygon' },
      },
    ]);
    expect(geometries).toEqual([{ type: 'Point', coordinates: [-66.1234568, -17.9876543] }]);
  });

  it('arma las features del store con su modo, el anillo cerrado y la precisión', () => {
    const open = RING.slice(0, -1) as [number, number][];
    expect(
      storeFeatures([
        { type: 'Polygon', coordinates: [open] },
        { type: 'Point', coordinates: [-66.123456789, -17.3] },
      ]),
    ).toEqual([
      {
        type: 'Feature',
        geometry: { type: 'Polygon', coordinates: [RING] },
        properties: { mode: 'polygon' },
      },
      {
        type: 'Feature',
        geometry: { type: 'Point', coordinates: [-66.1234568, -17.3] },
        properties: { mode: 'point' },
      },
    ]);
  });

  it('marca las geometrías de referencia con el modo pedido y descarta los huecos', () => {
    const [feature] = storeFeatures(
      [
        {
          type: 'Polygon',
          coordinates: [
            RING as [number, number][],
            [
              [-66.155, -17.395],
              [-66.154, -17.395],
              [-66.154, -17.394],
              [-66.155, -17.395],
            ],
          ],
        },
      ],
      SNAP_TARGET_MODE,
    );
    expect(feature.properties.mode).toBe(SNAP_TARGET_MODE);
    expect(feature.geometry.coordinates).toEqual([RING]);
  });
});
