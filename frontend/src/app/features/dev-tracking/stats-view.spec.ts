import { toStatsView } from './stats-view';

describe('toStatsView', () => {
  it('convierte una lista de objetos en tabla', () => {
    expect(toStatsView([{ device: 'poc-bus-1', received: 10, p50: 1.234 }])).toEqual({
      kind: 'table',
      columns: ['device', 'received', 'p50'],
      rows: [['poc-bus-1', '10', '1.23']],
    });
  });

  it('convierte un objeto de objetos en tabla con la clave', () => {
    expect(toStatsView({ 'poc-bus-1': { received: 3 } })).toEqual({
      kind: 'table',
      columns: ['clave', 'received'],
      rows: [['poc-bus-1', '3']],
    });
  });

  it('muestra como JSON cualquier otra forma', () => {
    expect(toStatsView({ uptime: 5 })).toEqual({ kind: 'raw', text: '{\n  "uptime": 5\n}' });
  });
});
