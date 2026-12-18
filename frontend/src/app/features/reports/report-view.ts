import { HttpErrorResponse } from '@angular/common/http';
import { AlertTypeCounts } from '../../api/models/alert-type-counts';
import { Direction } from '../../api/models/direction';
import { HeadwayResponse } from '../../api/models/headway-response';
import { OperationsDayResponse } from '../../api/models/operations-day-response';
import { OperationsReportResponse } from '../../api/models/operations-report-response';
import { DIRECTION_LABELS } from '../../shared/format/direction';
import { formatCount, formatDecimal } from '../../shared/format/number';
import { problemMessage, readProblem } from '../../shared/forms/problem-details';
import { formatDayName, formatShortDay, isMonday } from './report-periods';

export const DAY_LABEL_LIMIT = 14;
export const NO_LABEL = '\u00a0';

export function formatServiceTime(minutes: number): string {
  const total = Math.max(0, Math.round(minutes));
  if (total < 60) {
    return `${total} min`;
  }
  if (total < 600) {
    const rest = total % 60;
    return rest === 0 ? `${Math.floor(total / 60)} h` : `${Math.floor(total / 60)} h ${rest} min`;
  }
  return `${formatCount(Math.round(total / 60))} h`;
}

export function formatReportKm(km: number): string {
  return `${formatDecimal(km)} km`;
}

export function formatMinutesValue(minutes: number | null): string {
  return minutes === null ? '—' : `${formatDecimal(minutes)} min`;
}

export function totalAlerts(alerts: AlertTypeCounts): number {
  return alerts.offRoute + alerts.stopped + alerts.noSignal;
}

export function alertBreakdown(alerts: AlertTypeCounts): string {
  return [
    `${formatCount(alerts.offRoute)} fuera de ruta`,
    `${formatCount(alerts.stopped)} ${alerts.stopped === 1 ? 'detenido' : 'detenidos'}`,
    `${formatCount(alerts.noSignal)} sin señal`,
  ].join(' · ');
}

export function fleetBreakdown(buses: number, drivers: number): string {
  return `${formatCount(buses)} ${buses === 1 ? 'bus' : 'buses'} · ${formatCount(drivers)} ${drivers === 1 ? 'chofer' : 'choferes'}`;
}

export function hasOperation(report: OperationsReportResponse): boolean {
  const totals = report.totals;
  return (
    totals.completedTrips + totals.incompleteTrips + totals.unmeasuredTrips > 0 ||
    totals.serviceMinutes > 0 ||
    totals.shifts > 0 ||
    totalAlerts(totals.alerts) > 0 ||
    report.buses.length > 0
  );
}

export interface DayBar {
  date: string;
  value: number;
  heightPercent: number;
  label: string;
  valueLabel: string | null;
  isToday: boolean;
}

export function dayBars(days: readonly OperationsDayResponse[], today: string): DayBar[] {
  const max = Math.max(0, ...days.map((day) => day.completedTrips));
  const labelAll = days.length <= DAY_LABEL_LIMIT;
  return days.map((day, index) => ({
    date: day.date,
    value: day.completedTrips,
    heightPercent: max === 0 ? 0 : Math.max(2, Math.round((day.completedTrips / max) * 100)),
    label: labelAll || index === 0 || isMonday(day.date) ? formatShortDay(day.date) : NO_LABEL,
    valueLabel: labelAll ? formatCount(day.completedTrips) : null,
    isToday: day.date === today,
  }));
}

export function dayBarsDescription(days: readonly OperationsDayResponse[]): string {
  if (days.length === 0) {
    return 'Sin días en el periodo.';
  }
  const first = days[0];
  const last = days[days.length - 1];
  const best = days.reduce((top, day) => (day.completedTrips > top.completedTrips ? day : top));
  const span =
    days.length === 1
      ? `del ${formatDayName(first.date).toLowerCase()}`
      : `del ${formatDayName(first.date).toLowerCase()} al ${formatDayName(last.date).toLowerCase()}`;
  if (best.completedTrips === 0) {
    return `Vueltas completas por día ${span}: ninguna.`;
  }
  return `Vueltas completas por día ${span}; el máximo es el ${formatDayName(best.date).toLowerCase()} con ${formatCount(best.completedTrips)}.`;
}

export interface HeadwayBandRow {
  key: string;
  label: string;
  median: number | null;
  samples: number;
  widthPercent: number;
}

export interface HeadwayGroup {
  id: string;
  title: string;
  bands: HeadwayBandRow[];
}

export function headwayGroups(
  headways: readonly HeadwayResponse[],
  showLine: boolean,
): HeadwayGroup[] {
  const bands = new Map<string, { label: string; fromLocal: string }>();
  for (const item of headways) {
    bands.set(item.band.key, { label: item.band.label, fromLocal: item.band.fromLocal });
  }
  const orderedBands = [...bands.entries()].sort((a, b) =>
    a[1].fromLocal.localeCompare(b[1].fromLocal),
  );
  const max = Math.max(0, ...headways.map((item) => item.medianMinutes));
  const groups = new Map<
    string,
    { lineCode: string; direction: Direction; items: HeadwayResponse[] }
  >();
  for (const item of headways) {
    const id = `${item.lineId}:${item.direction}`;
    const group = groups.get(id) ?? {
      lineCode: item.lineCode,
      direction: item.direction,
      items: [],
    };
    group.items.push(item);
    groups.set(id, group);
  }
  return [...groups.entries()].map(([id, group]) => ({
    id,
    title: showLine
      ? `Línea ${group.lineCode} · ${DIRECTION_LABELS[group.direction]}`
      : DIRECTION_LABELS[group.direction],
    bands: orderedBands.map(([key, band]) => {
      const item = group.items.find((candidate) => candidate.band.key === key);
      return {
        key,
        label: band.label,
        median: item?.medianMinutes ?? null,
        samples: item?.samples ?? 0,
        widthPercent:
          item && max > 0 ? Math.max(4, Math.round((item.medianMinutes / max) * 100)) : 0,
      };
    }),
  }));
}

export function reportErrorMessage(error: unknown): string {
  const problem = readProblem(error);
  if (problem?.status === 400) {
    const first = Object.values(problem.errors)[0]?.[0];
    return first ?? problem.detail ?? 'El periodo elegido no es válido.';
  }
  if (problem?.status === 404) {
    return 'La línea elegida ya no existe o no pertenece a la central. Elija otra línea.';
  }
  return problemMessage(error);
}

export async function readBlobError(error: unknown): Promise<unknown> {
  if (!(error instanceof HttpErrorResponse) || !(error.error instanceof Blob)) {
    return error;
  }
  try {
    const text = await error.error.text();
    return new HttpErrorResponse({
      error: text,
      headers: error.headers,
      status: error.status,
      statusText: error.statusText,
      url: error.url ?? undefined,
    });
  } catch {
    return error;
  }
}

export function contentDispositionFilename(header: string | null): string | null {
  if (!header) {
    return null;
  }
  const encoded = decodeFilename(/filename\*\s*=\s*[^']*'[^']*'([^;]+)/i.exec(header)?.[1]);
  if (encoded) {
    return encoded;
  }
  const plain = /filename\s*=\s*("([^"]*)"|[^;]+)/i.exec(header);
  const name = (plain?.[2] ?? plain?.[1] ?? '').trim();
  return name === '' ? null : name;
}

function decodeFilename(value: string | undefined): string | null {
  if (!value) {
    return null;
  }
  try {
    const name = decodeURIComponent(value.trim().replace(/^"|"$/g, ''));
    return name === '' ? null : name;
  } catch {
    return null;
  }
}

export function defaultExportFilename(lineCode: string | null, from: string, to: string): string {
  return `operacion_${lineCode ?? 'todas'}_${from}_${to}.xlsx`;
}
