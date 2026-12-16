import { dateRangeError, EMPTY_SHIFT_FILTERS, shiftListParams } from './shift-filters';

describe('shiftListParams', () => {
  it('sin filtros solo pagina', () => {
    expect(shiftListParams(EMPTY_SHIFT_FILTERS, 1, 20)).toEqual({ page: 1, pageSize: 20 });
  });

  it('convierte el rango de días de La Paz a UTC con "hasta" incluido', () => {
    const params = shiftListParams(
      { ...EMPTY_SHIFT_FILTERS, from: '2026-12-01', to: '2026-12-15' },
      2,
      20,
    );
    expect(params.from).toBe('2026-12-01T04:00:00.000Z');
    expect(params.to).toBe('2026-12-16T04:00:00.000Z');
    expect(params.page).toBe(2);
  });

  it('envía estado, línea, bus, chofer y búsqueda', () => {
    expect(
      shiftListParams(
        {
          status: 'ForceClosed',
          lineId: 'linea-105',
          busId: 'bus-12',
          driverId: 'chofer-1',
          from: '',
          to: '',
          q: '  12 ',
        },
        1,
        20,
      ),
    ).toEqual({
      page: 1,
      pageSize: 20,
      status: 'ForceClosed',
      lineId: 'linea-105',
      busId: 'bus-12',
      driverId: 'chofer-1',
      q: '12',
    });
  });

  it('avisa un rango invertido', () => {
    expect(dateRangeError({ from: '2026-12-15', to: '2026-12-01' })).toContain('anterior');
    expect(dateRangeError({ from: '2026-12-01', to: '2026-12-01' })).toBeNull();
    expect(dateRangeError({ from: '', to: '2026-12-01' })).toBeNull();
  });
});
