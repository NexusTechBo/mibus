import { LngLat } from '../map/geojson';
import {
  closeRing,
  formatArea,
  isRingClosed,
  openRing,
  ringAreaM2,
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
});
