import { mergeEdits } from '../../../shared/forms/concurrency';
import { LngLat } from '../../../shared/map/geojson';
import { ROUTE_LINE, routeResponse } from '../../../testing/panel-testing';
import {
  addLandmark,
  checkRoute,
  hasBlockingIssues,
  MISSING_LINE_MESSAGE,
  moveLandmark,
  parseLandmarks,
  parseLine,
  relocateLandmark,
  removeLandmark,
  renameLandmark,
  reversedRoute,
  routeEditModel,
  routeServerErrors,
  serializeLandmarks,
  serializeLine,
  toCreateRequest,
  toUpdateRequest,
} from './route-edit-model';

describe('route-edit-model', () => {
  it('serializa la ruta y arma los pedidos con los nombres recortados', () => {
    const model = routeEditModel(routeResponse());
    expect(parseLine(model.geometry)).toEqual(ROUTE_LINE);
    expect(parseLandmarks(model.landmarks).map((item) => item.name)).toEqual([
      'Plaza Colón',
      'La Cancha',
    ]);

    const edited = {
      ...model,
      landmarks: serializeLandmarks([{ name: '  Terminal  ', point: [-66.16, -17.3901] }]),
    };
    expect(toUpdateRequest(edited, 31)).toEqual({
      geometry: { type: 'LineString', coordinates: ROUTE_LINE },
      landmarks: [{ name: 'Terminal', point: { type: 'Point', coordinates: [-66.16, -17.3901] } }],
      rowVersion: 31,
    });
    expect(toCreateRequest(edited, 'linea-105', 'Inbound')).toEqual({
      lineId: 'linea-105',
      direction: 'Inbound',
      geometry: { type: 'LineString', coordinates: ROUTE_LINE },
      landmarks: [{ name: 'Terminal', point: { type: 'Point', coordinates: [-66.16, -17.3901] } }],
    });
    expect(routeEditModel(null)).toEqual({ geometry: '', landmarks: '' });
    expect(serializeLine([])).toBe('');
  });

  it('lleva los errores 400 a los vértices, las filas y el resto', () => {
    const errors = routeServerErrors(
      {
        'geometry.coordinates[2]': ['Hay un salto de 1200 m entre los puntos 2 y 3.'],
        geometry: ['La ruta mide 300 m; debe medir al menos 500 m.'],
        'landmarks[1].point': ['El punto «La Cancha» está a 400 m de la ruta.'],
        'landmarks[1].name': ['Ingrese el nombre.'],
        landmarks: ['Como máximo 50.'],
        lineId: ['La línea no existe.'],
      },
      ROUTE_LINE,
    );
    expect(errors.vertices).toEqual([
      {
        index: 2,
        position: ROUTE_LINE[2],
        message: 'Hay un salto de 1200 m entre los puntos 2 y 3.',
      },
    ]);
    expect(errors.geometry).toEqual(['La ruta mide 300 m; debe medir al menos 500 m.']);
    expect(errors.rows).toEqual({
      1: ['El punto «La Cancha» está a 400 m de la ruta.', 'Ingrese el nombre.'],
    });
    expect(errors.landmarks).toEqual(['Como máximo 50.']);
    expect(errors.general).toEqual(['La línea no existe.']);
  });

  it('combina la geometría y los puntos por separado ante un conflicto', () => {
    const original = routeEditModel(routeResponse());
    const edited = {
      ...original,
      landmarks: serializeLandmarks([{ name: 'Terminal', point: [-66.16, -17.39] }]),
    };
    const otherLine: LngLat[] = [
      [-66.17, -17.391],
      [-66.15, -17.391],
    ];
    const latest = { ...original, geometry: serializeLine(otherLine) };
    const merged = mergeEdits(original, edited, latest);
    expect(parseLine(merged.geometry)).toEqual(otherLine);
    expect(parseLandmarks(merged.landmarks)).toEqual([
      { name: 'Terminal', point: [-66.16, -17.39] },
    ]);
  });

  it('opera los puntos de referencia y agrega uno nuevo según el recorrido', () => {
    const list = [
      { name: 'Plaza Colón', point: [-66.168, -17.3901] as LngLat },
      { name: 'La Cancha', point: [-66.158, -17.3899] as LngLat },
    ];
    const added = addLandmark(list, { name: '', point: [-66.163, -17.3902] }, ROUTE_LINE);
    expect(added.index).toBe(1);
    expect(added.landmarks.map((item) => item.name)).toEqual(['Plaza Colón', '', 'La Cancha']);
    expect(addLandmark(list, { name: 'X', point: [-66.1, -17.3] }, null).index).toBe(2);

    expect(renameLandmark(list, 1, 'Mercado')[1].name).toBe('Mercado');
    expect(relocateLandmark(list, 0, [-66.169, -17.39])[0].point).toEqual([-66.169, -17.39]);
    expect(removeLandmark(list, 0).map((item) => item.name)).toEqual(['La Cancha']);
    expect(moveLandmark(list, 1, -1).map((item) => item.name)).toEqual([
      'La Cancha',
      'Plaza Colón',
    ]);
    expect(moveLandmark(list, 1, 1)).toEqual(list);

    const reversed = reversedRoute(ROUTE_LINE, list);
    expect(reversed.line[0]).toEqual(ROUTE_LINE[3]);
    expect(reversed.landmarks.map((item) => item.name)).toEqual(['La Cancha', 'Plaza Colón']);
  });

  it('pre-valida el recorrido: obligatorio, largo, salto, puntos lejos y nombres', () => {
    expect(checkRoute(null, []).geometryErrors).toEqual([MISSING_LINE_MESSAGE]);
    expect(hasBlockingIssues(checkRoute(null, []))).toBe(true);
    expect(checkRoute([[-66.17, -17.39]], []).geometryErrors[0]).toContain('al menos 2 puntos');

    const short = checkRoute(
      [
        [-66.17, -17.39],
        [-66.169, -17.39],
      ],
      [],
    );
    expect(short.geometryWarnings[0]).toContain('debe medir al menos 500 m');
    expect(hasBlockingIssues(short)).toBe(false);

    const jumped = checkRoute(
      [
        [-66.17, -17.39],
        [-66.169, -17.39],
        [-66.15, -17.39],
      ],
      [],
    );
    expect(jumped.jumpIndex).toBe(2);
    expect(jumped.geometryWarnings[0]).toContain('entre los puntos 2 y 3');

    const many = Array.from({ length: 5001 }, (_, index) => [-66.17 + index * 0.00001, -17.39]);
    expect(checkRoute(many as LngLat[], []).geometryErrors[0]).toContain('como máximo 5000');

    const landmarks = checkRoute(ROUTE_LINE, [
      { name: ' ', point: [-66.168, -17.3901] },
      { name: 'Lejos', point: [-66.16, -17.4] },
    ]);
    expect(landmarks.rowErrors).toEqual({ 0: 'Ingrese el nombre del punto de referencia.' });
    expect(landmarks.rowWarnings[1]).toContain('del recorrido; debe estar a 150 m o menos');
    expect(hasBlockingIssues(landmarks)).toBe(true);

    const tooMany = checkRoute(
      ROUTE_LINE,
      Array.from({ length: 51 }, (_, index) => ({
        name: `P${index}`,
        point: [-66.168, -17.39] as LngLat,
      })),
    );
    expect(tooMany.landmarkErrors[0]).toContain('como máximo 50');
  });
});
