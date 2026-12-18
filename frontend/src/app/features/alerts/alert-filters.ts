import { ListAlerts$Params } from '../../api/fn/alerts/list-alerts';
import { AlertStatus } from '../../api/models/alert-status';
import { AlertType } from '../../api/models/alert-type';
import { addDays, laPazDayStartIso } from '../../shared/format/date-time';

export const ALERT_HISTORY_PAGE_SIZE = 20;

export type AcknowledgedFilter = 'all' | 'yes' | 'no';

export interface AlertHistoryFilters {
  lineId: string;
  type: 'all' | AlertType;
  status: 'all' | AlertStatus;
  acknowledged: AcknowledgedFilter;
  from: string;
  to: string;
}

export const EMPTY_ALERT_FILTERS: AlertHistoryFilters = {
  lineId: '',
  type: 'all',
  status: 'all',
  acknowledged: 'all',
  from: '',
  to: '',
};

export function alertDateRangeError(filters: Pick<AlertHistoryFilters, 'from' | 'to'>) {
  return filters.from !== '' && filters.to !== '' && filters.to < filters.from
    ? 'La fecha "hasta" no puede ser anterior a la fecha "desde".'
    : null;
}

export function alertHistoryParams(
  filters: AlertHistoryFilters,
  page: number,
  pageSize = ALERT_HISTORY_PAGE_SIZE,
): ListAlerts$Params {
  const params: ListAlerts$Params = { page, pageSize };
  if (filters.lineId !== '') {
    params.lineId = filters.lineId;
  }
  if (filters.type !== 'all') {
    params.type = filters.type;
  }
  if (filters.status !== 'all') {
    params.status = filters.status;
  }
  if (filters.acknowledged !== 'all') {
    params.acknowledged = filters.acknowledged === 'yes';
  }
  const from = filters.from !== '' ? laPazDayStartIso(filters.from) : null;
  if (from) {
    params.from = from;
  }
  const nextDay = filters.to !== '' ? addDays(filters.to, 1) : null;
  const to = nextDay ? laPazDayStartIso(nextDay) : null;
  if (to) {
    params.to = to;
  }
  return params;
}
