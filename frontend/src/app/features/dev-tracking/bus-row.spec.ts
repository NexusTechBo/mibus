import { toBusRow } from './bus-row';
import { BusMoved, POC_LINE_ID } from './tracking.models';

const base: BusMoved = {
  busId: 'b001',
  lineId: POC_LINE_ID,
  direction: 'Outbound',
  lat: -17.393512,
  lng: -66.157049,
  speedKmh: 23.4,
  heading: 270,
  recordedAt: '2026-12-03T14:05:10.000Z',
};
const now = Date.parse('2026-12-03T14:05:17.000Z');

describe('toBusRow', () => {
  it('formatea velocidad, rumbo, coordenadas y hora de La Paz', () => {
    expect(toBusRow(base, now)).toEqual({
      busId: 'b001',
      direction: 'Ida',
      lat: '-17.39351',
      lng: '-66.15705',
      speed: '23,4 km/h',
      heading: '270°',
      ageSeconds: 7,
      recordedAt: '10:05:10',
    });
  });

  it('muestra "—" cuando velocidad y rumbo vienen null (no 0 ni norte)', () => {
    const row = toBusRow({ ...base, speedKmh: null, heading: null }, now);
    expect(row.speed).toBe('—');
    expect(row.heading).toBe('—');
  });

  it('muestra 0 cuando la velocidad y el rumbo son realmente 0', () => {
    const row = toBusRow({ ...base, speedKmh: 0, heading: 0 }, now);
    expect(row.speed).toBe('0 km/h');
    expect(row.heading).toBe('0°');
  });
});
