import { ListShifts$Params } from '../../api/fn/shifts/list-shifts';
import { ShiftStatus } from '../../api/models/shift-status';
import { addDays, laPazDayStartIso } from '../../shared/format/date-time';

export interface ShiftFilters {
  status: 'all' | ShiftStatus;
  lineId: string;
  busId: string;
  driverId: string;
  from: string;
  to: string;
  q: string;
}

export const EMPTY_SHIFT_FILTERS: ShiftFilters = {
  status: 'all',
  lineId: '',
  busId: '',
  driverId: '',
  from: '',
  to: '',
  q: '',
};

export function dateRangeError(filters: Pick<ShiftFilters, 'from' | 'to'>): string | null {
  return filters.from !== '' && filters.to !== '' && filters.to < filters.from
    ? 'La fecha "hasta" no puede ser anterior a la fecha "desde".'
    : null;
}

export function shiftListParams(
  filters: ShiftFilters,
  page: number,
  pageSize: number,
): ListShifts$Params {
  const nextDay = filters.to !== '' ? addDays(filters.to, 1) : null;
  const params: ListShifts$Params = { page, pageSize };
  if (filters.status !== 'all') {
    params.status = filters.status;
  }
  if (filters.lineId !== '') {
    params.lineId = filters.lineId;
  }
  if (filters.busId !== '') {
    params.busId = filters.busId;
  }
  if (filters.driverId !== '') {
    params.driverId = filters.driverId;
  }
  const from = filters.from !== '' ? laPazDayStartIso(filters.from) : null;
  if (from) {
    params.from = from;
  }
  const to = nextDay ? laPazDayStartIso(nextDay) : null;
  if (to) {
    params.to = to;
  }
  const q = filters.q.trim();
  if (q !== '') {
    params.q = q;
  }
  return params;
}
