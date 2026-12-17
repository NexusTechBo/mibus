import { LngLat } from '../map/geojson';
import {
  closeRing,
  cumulativeDistances,
  distanceM,
  formatArea,
  insertByProgress,
  isRingClosed,
  lineLengthM,
  longestJump,
  openRing,
  projectOnLine,
  reverseLine,
  ringAreaM2,
  routeProgresses,
  simplifyLine,
  trimLine,
  vertexCount,
} from './geo-measure';

const SQUARE: LngLat[] = [
  [-66.16, -17.4],
  [-66.15, -17.4],
  [-66.15, -17.39],
  [-66.16, -17.39],
  [-66.16, -17.4],
];

describe('geo-measure', () => {
  it('cierra y abre el anillo sin duplicar el cierre', () => {
    const open = SQUARE.slice(0, -1);
    expect(isRingClosed(open)).toBe(false);
    expect(isRingClosed(SQUARE)).toBe(true);
    expect(closeRing(open)).toEqual(SQUARE);
    expect(closeRing(SQUARE)).toEqual(SQUARE);
    expect(openRing(SQUARE)).toEqual(open);
    expect(closeRing([])).toEqual([]);
  });

  it('cuenta los vértices sin el punto de cierre', () => {
    expect(vertexCount(SQUARE)).toBe(4);
    expect(vertexCount(SQUARE.slice(0, -1))).toBe(4);
  });

  it('calcula el área aproximada de un anillo en Cochabamba', () => {
    const expected = 0.01 * 111_320 * Math.cos((17.395 * Math.PI) / 180) * (0.01 * 110_574);
    expect(Math.abs(ringAreaM2(SQUARE) - expected) / expected).toBeLessThan(0.01);
    expect(ringAreaM2([...SQUARE].reverse())).toBeCloseTo(ringAreaM2(SQUARE), 3);
    expect(ringAreaM2(SQUARE.slice(0, 2))).toBe(0);
  });

  it('muestra hectáreas bajo 1 km² y km² desde ahí', () => {
    expect(formatArea(352_000)).toBe('35,2 ha');
    expect(formatArea(10_000)).toBe('1 ha');
    expect(formatArea(2_345_678)).toBe('2,35 km²');
    expect(formatArea(null)).toBe('—');
  });

  describe('líneas', () => {
    const STRAIGHT: LngLat[] = [
      [-66.16, -17.4],
      [-66.155, -17.4],
      [-66.15, -17.4],
    ];
    const KM_PER_HUNDREDTH = 0.01 * 111_195 * Math.cos((17.4 * Math.PI) / 180);

    const A = -66.16;
    const B = -66.15;
    const OUT_LAT = -17.4;
    const BACK_LAT = -17.4001;
    const RACKET: LngLat[] = [
      [A, OUT_LAT],
      [-66.155, OUT_LAT],
      [B, OUT_LAT],
      [B, BACK_LAT],
      [-66.155, BACK_LAT],
      [A, BACK_LAT],
    ];

    function near(actual: number, expected: number, toleranceM = 2) {
      expect(Math.abs(actual - expected)).toBeLessThan(toleranceM);
    }

    it('mide el largo de una línea conocida y sus distancias acumuladas', () => {
      const length = lineLengthM(STRAIGHT);
      expect(Math.abs(length - KM_PER_HUNDREDTH) / KM_PER_HUNDREDTH).toBeLessThan(0.005);
      const distances = cumulativeDistances(STRAIGHT);
      expect(distances).toHaveLength(3);
      expect(distances[0]).toBe(0);
      near(distances[1], length / 2, 0.5);
      expect(distances[2]).toBeCloseTo(length, 6);
      expect(lineLengthM([STRAIGHT[0]])).toBe(0);
      expect(lineLengthM([])).toBe(0);
      expect(cumulativeDistances([])).toEqual([]);
    });

    it('encuentra el salto más largo entre dos vértices', () => {
      const withJump: LngLat[] = [...STRAIGHT, [-66.135, -17.4], [-66.134, -17.4]];
      const jump = longestJump(withJump)!;
      expect(jump.fromIndex).toBe(2);
      expect(jump.toIndex).toBe(3);
      near(jump.lengthM, distanceM([-66.15, -17.4], [-66.135, -17.4]), 0.001);
      expect(jump.lengthM).toBeGreaterThan(1500);
      expect(longestJump([STRAIGHT[0]])).toBeNull();
    });

    it('simplifica con Douglas-Peucker conservando los extremos y lo que supera la tolerancia', () => {
      const noisy: LngLat[] = [
        [-66.16, -17.4],
        [-66.157, -17.400005],
        [-66.153, -17.399995],
        [-66.15, -17.4],
        [-66.150005, -17.396],
        [-66.149995, -17.393],
        [-66.15, -17.39],
      ];
      expect(simplifyLine(noisy, 5)).toEqual([noisy[0], noisy[3], noisy[6]]);
      expect(simplifyLine(noisy, 0.1)).toEqual(noisy);
      expect(simplifyLine(noisy, 1000)).toEqual([noisy[0], noisy[6]]);
      expect(simplifyLine(noisy, 0)).toEqual(noisy);
      expect(simplifyLine(STRAIGHT.slice(0, 2), 50)).toEqual(STRAIGHT.slice(0, 2));
    });

    it('recorta el inicio y el fin interpolando los extremos', () => {
      const length = lineLengthM(STRAIGHT);
      const trimmed = trimLine(STRAIGHT, 100, length - 200);
      expect(trimmed).toHaveLength(3);
      expect(trimmed[1]).toEqual(STRAIGHT[1]);
      near(distanceM(STRAIGHT[0], trimmed[0]), 100, 0.5);
      near(distanceM(trimmed[2], STRAIGHT[2]), 200, 0.5);
      near(lineLengthM(trimmed), length - 300, 0.5);
      expect(trimmed[0][1]).toBeCloseTo(-17.4, 9);

      const insideOneSegment = trimLine(STRAIGHT, 600, 700);
      expect(insideOneSegment).toHaveLength(2);
      near(lineLengthM(insideOneSegment), 100, 0.5);

      expect(trimLine(STRAIGHT, 0, length)).toEqual(STRAIGHT);
      expect(trimLine(STRAIGHT, -50, length + 50)).toEqual(STRAIGHT);
      expect(trimLine(STRAIGHT, 600, 500)).toEqual([]);
    });

    it('invierte la línea sin modificar la original', () => {
      const copy = [...STRAIGHT];
      expect(reverseLine(STRAIGHT)).toEqual([STRAIGHT[2], STRAIGHT[1], STRAIGHT[0]]);
      expect(STRAIGHT).toEqual(copy);
    });

    it('proyecta un punto sobre la línea con su avance y distancia', () => {
      const length = lineLengthM(STRAIGHT);
      const projection = projectOnLine([-66.1575, -17.4009], STRAIGHT)!;
      near(projection.progressM, length / 4, 1);
      near(projection.distanceM, 0.0009 * 111_195, 1);
      expect(projectOnLine([-66.17, -17.4], STRAIGHT)!.progressM).toBe(0);
      near(projectOnLine([-66.14, -17.4], STRAIGHT)!.progressM, length, 0.001);
      expect(projectOnLine([-66.16, -17.4], [])).toBeNull();
    });

    it('en una ruta raqueta proyecta en el carril más cercano y respeta el avance mínimo', () => {
      const leg = lineLengthM(RACKET.slice(0, 3));
      const turn = distanceM(RACKET[2], RACKET[3]);

      const outbound = projectOnLine([-66.157, OUT_LAT], RACKET)!;
      near(outbound.progressM, leg * 0.3);
      near(outbound.distanceM, 0, 0.5);

      const inbound = projectOnLine([-66.157, BACK_LAT], RACKET)!;
      near(inbound.progressM, leg + turn + leg * 0.7);

      const later = projectOnLine([-66.157, OUT_LAT], RACKET, leg + turn)!;
      near(later.progressM, leg + turn + leg * 0.7);
      near(later.distanceM, turn, 0.5);
    });

    it('en una ruta que vuelve por el mismo camino toma el primer paso desde el avance pedido', () => {
      const sameRoad: LngLat[] = [...STRAIGHT, [-66.155, -17.4], [-66.16, -17.4]];
      const length = lineLengthM(STRAIGHT);
      near(projectOnLine([-66.157, -17.4], sameRoad)!.progressM, length * 0.3);
      near(projectOnLine([-66.157, -17.4], sameRoad, length)!.progressM, length * 1.7);
    });

    it('calcula el avance de los puntos de referencia en orden', () => {
      const leg = lineLengthM(RACKET.slice(0, 3));
      const turn = distanceM(RACKET[2], RACKET[3]);
      const progresses = routeProgresses(
        [
          [-66.159, OUT_LAT],
          [B, -17.40005],
          [-66.159, BACK_LAT],
        ],
        RACKET,
      );
      near(progresses[0]!, leg * 0.1);
      near(progresses[1]!, leg, 6);
      near(progresses[2]!, leg + turn + leg * 0.9);
      expect(routeProgresses([[-66.159, OUT_LAT]], [])).toEqual([null]);
    });

    describe('insertByProgress en una ruta raqueta', () => {
      interface Landmark {
        name: string;
        position: LngLat;
      }
      const positionOf = (landmark: Landmark) => landmark.position;
      const start: Landmark = { name: 'Inicio', position: [-66.159, OUT_LAT] };
      const back: Landmark = { name: 'Regreso', position: [-66.159, BACK_LAT] };

      function insert(items: Landmark[], name: string, position: LngLat): string[] {
        return insertByProgress(items, { name, position }, RACKET, positionOf).map(
          (landmark) => landmark.name,
        );
      }

      it('ubica el retorno entre la ida y la vuelta', () => {
        expect(insert([start, back], 'Retorno', [B, -17.40005])).toEqual([
          'Inicio',
          'Retorno',
          'Regreso',
        ]);
      });

      it('ubica los puntos de cada carril según el avance', () => {
        expect(insert([start, back], 'Ida', [-66.155, OUT_LAT])).toEqual([
          'Inicio',
          'Ida',
          'Regreso',
        ]);
        expect(insert([start, back], 'Vuelta', [-66.155, BACK_LAT])).toEqual([
          'Inicio',
          'Vuelta',
          'Regreso',
        ]);
        expect(insert([start, back], 'Antes', [-66.1599, OUT_LAT])).toEqual([
          'Antes',
          'Inicio',
          'Regreso',
        ]);
        expect(insert([start, back], 'Final', [-66.1599, BACK_LAT])).toEqual([
          'Inicio',
          'Regreso',
          'Final',
        ]);
      });

      it('agrega al final sin línea o sin puntos previos', () => {
        expect(insertByProgress([start], back, [], positionOf)).toEqual([start, back]);
        expect(insertByProgress([], start, RACKET, positionOf)).toEqual([start]);
      });
    });
  });
});
