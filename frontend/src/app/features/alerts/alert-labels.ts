import { AlertCloseReason } from '../../api/models/alert-close-reason';
import { AlertResponse } from '../../api/models/alert-response';
import { AlertType } from '../../api/models/alert-type';
import { formatLaPaz } from '../../shared/format/date-time';
import { IconName } from '../../shared/ui/icon';
import { busLabel } from '../monitoring/labels';
import { formatDistance } from '../monitoring/live-indicators';

export const ALERT_TYPES: readonly AlertType[] = ['OffRoute', 'Stopped', 'NoSignal'];

export const ALERT_TYPE_LABELS: Record<AlertType, string> = {
  OffRoute: 'Fuera de ruta',
  Stopped: 'Detenido',
  NoSignal: 'Sin señal',
};

export const ALERT_TYPE_ICONS: Record<AlertType, IconName> = {
  OffRoute: 'alert',
  Stopped: 'clock',
  NoSignal: 'signalOff',
};

export const CLOSE_REASON_LABELS: Record<NonNullable<AlertCloseReason>, string> = {
  Resolved: 'Se resolvió',
  ShiftEnded: 'Terminó el turno',
};

export const ACKNOWLEDGE_NOTE_MAX_LENGTH = 500;

export function alertElapsed(alert: AlertResponse, nowMs: number): string {
  const end = alert.closedAt ? Date.parse(alert.closedAt) : nowMs;
  const minutes = Math.floor(Math.max(0, end - Date.parse(alert.startedAt)) / 60_000);
  if (minutes < 1) {
    return 'menos de 1 min';
  }
  if (minutes < 60) {
    return `${minutes} min`;
  }
  return `${Math.floor(minutes / 60)} h ${minutes % 60} min`;
}

export function alertHeadline(alert: AlertResponse, nowMs: number): string {
  const bus = busLabel(alert.internalNumber);
  switch (alert.type) {
    case 'OffRoute':
      return `${bus} fuera de ruta`;
    case 'Stopped':
      return `${bus} detenido ${alertElapsed(alert, nowMs)}`;
    case 'NoSignal':
      return `${bus} sin señal ${alertElapsed(alert, nowMs)}`;
  }
}

export function alertDetail(alert: AlertResponse, nowMs: number): string {
  const near = alert.landmarkName ? `Cerca de ${alert.landmarkName}` : null;
  switch (alert.type) {
    case 'OffRoute': {
      const since = `hace ${alertElapsed(alert, nowMs)}`;
      return alert.peakOffRouteM !== null
        ? `A ${formatDistance(alert.peakOffRouteM)} del recorrido · ${since}`
        : `Desde ${since}`;
    }
    case 'Stopped':
      return near ?? `Desde las ${formatLaPaz(alert.startedAt, 'time')}`;
    case 'NoSignal':
      return `${alert.driver.fullName} · última señal a las ${formatLaPaz(alert.startedAt, 'time')}`;
  }
}

export function acknowledgementText(alert: AlertResponse): string | null {
  if (!alert.acknowledgedAt) {
    return null;
  }
  const who = alert.acknowledgedByName ?? 'alguien de la central';
  return `Atendida por ${who} el ${formatLaPaz(alert.acknowledgedAt)}`;
}

export function closeText(alert: AlertResponse): string {
  if (alert.status === 'Open' || !alert.closeReason) {
    return 'Abierta';
  }
  return `${CLOSE_REASON_LABELS[alert.closeReason]} · ${formatLaPaz(alert.closedAt)}`;
}
