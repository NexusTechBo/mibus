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
  it('formatea un payload viejo sin campos nuevos: velocidad, rumbo, coordenadas y hora de La Paz', () => {
    expect(toBusRow(base, now)).toEqual({
      busId: 'b001',
      internalNumber: '—',
      plate: '—',
      direction: 'Ida',
      lat: '-17.39351',
      lng: '-66.15705',
      speed: '23,4 km/h',
      avgSpeed: '—',
      progress: '—',
      occupancy: 'Sin dato reciente',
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

  it('muestra "—" cuando LineBusMoved omite velocidad y rumbo', () => {
    const { speedKmh: _speed, heading: _heading, ...withoutOptionals } = base;
    const row = toBusRow(withoutOptionals, now);
    expect(row.speed).toBe('—');
    expect(row.heading).toBe('—');
  });

  it('muestra 0 cuando la velocidad y el rumbo son realmente 0', () => {
    const row = toBusRow({ ...base, speedKmh: 0, heading: 0 }, now);
    expect(row.speed).toBe('0 km/h');
    expect(row.heading).toBe('0°');
  });

  it('muestra interno, placa, avance, velocidad promedio y ocupación', () => {
    const row = toBusRow(
      {
        ...base,
        internalNumber: '12',
        plate: '9001XYZ',
        progressM: 1830,
        routeLengthM: 4535,
        avgSpeedKmh: 18.24,
        occupancy: 'Seats',
      },
      now,
    );
    expect(row.internalNumber).toBe('12');
    expect(row.plate).toBe('9001XYZ');
    expect(row.progress).toBe('40%');
    expect(row.avgSpeed).toBe('18,2 km/h');
    expect(row.occupancy).toBe('Con asientos');
  });

  it.each([
    ['Empty', 'Vacío'],
    ['Seats', 'Con asientos'],
    ['Full', 'Lleno'],
    [null, 'Sin dato reciente'],
    [undefined, 'Sin dato reciente'],
  ] as const)('traduce la ocupación %s como "%s"', (occupancy, label) => {
    expect(toBusRow({ ...base, occupancy }, now).occupancy).toBe(label);
  });

  it('muestra "—" en el avance sin proyección o con largo de ruta inválido', () => {
    expect(toBusRow({ ...base, progressM: null, routeLengthM: 4535 }, now).progress).toBe('—');
    expect(toBusRow({ ...base, progressM: 100, routeLengthM: null }, now).progress).toBe('—');
    expect(toBusRow({ ...base, progressM: 100, routeLengthM: 0 }, now).progress).toBe('—');
  });

  it('acota el avance entre 0 % y 100 %', () => {
    expect(toBusRow({ ...base, progressM: 0, routeLengthM: 4535 }, now).progress).toBe('0%');
    expect(toBusRow({ ...base, progressM: 4535, routeLengthM: 4535 }, now).progress).toBe('100%');
    expect(toBusRow({ ...base, progressM: 5000, routeLengthM: 4535 }, now).progress).toBe('100%');
  });

  it('muestra 0 km/h de velocidad promedio cuando es realmente 0', () => {
    expect(toBusRow({ ...base, avgSpeedKmh: 0 }, now).avgSpeed).toBe('0 km/h');
  });
});
