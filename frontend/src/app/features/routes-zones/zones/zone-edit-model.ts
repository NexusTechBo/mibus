import { ZoneResponse } from '../../../api/models/zone-response';
import { closeRing } from '../../../shared/geo/geo-measure';
import { LngLat } from '../../../shared/map/geojson';
import { zoneRing } from './zone-map';

export interface ZoneEditModel {
  name: string;
  geometry: string;
}

export interface VertexError {
  index: number;
  position: LngLat | null;
  message: string;
}

export const MAX_ZONE_VERTICES = 2000;
export const ZONE_NAME_MAX_LENGTH = 120;

const VERTEX_ERROR_KEY = /^geometry\.coordinates\[0\]\[(\d+)\]$/i;
const BOUNDARY_ERROR_KEY = /^geometry(\.|\[|$)/i;

export function serializeRing(positions: readonly LngLat[] | null | undefined): string {
  return positions && positions.length > 0 ? JSON.stringify(closeRing(positions)) : '';
}

export function parseRing(value: string): LngLat[] | null {
  if (value === '') {
    return null;
  }
  const parsed: unknown = JSON.parse(value);
  return Array.isArray(parsed) ? (parsed as LngLat[]) : null;
}

export function zoneEditModel(zone: ZoneResponse | null): ZoneEditModel {
  return {
    name: zone?.name ?? '',
    geometry: zone ? serializeRing(zoneRing(zone)) : '',
  };
}

export function overlappingZoneId(body: unknown): string | null {
  let value = body;
  if (typeof value === 'string') {
    try {
      value = JSON.parse(value);
    } catch {
      return null;
    }
  }
  const zoneId =
    typeof value === 'object' && value !== null
      ? (value as Record<string, unknown>)['zoneId']
      : undefined;
  return typeof zoneId === 'string' && zoneId.trim() !== '' ? zoneId : null;
}

export function overlappingZoneByName<Z extends { name: string }>(
  detail: string | null,
  zones: readonly Z[],
): Z | null {
  if (!detail) {
    return null;
  }
  const text = detail.toLocaleLowerCase('es');
  return (
    zones
      .filter((zone) => text.includes(`«${zone.name.toLocaleLowerCase('es')}»`))
      .sort((a, b) => b.name.length - a.name.length)[0] ?? null
  );
}

export function vertexErrors(
  errors: Record<string, string[]>,
  sentRing: readonly LngLat[],
): VertexError[] {
  return Object.entries(errors)
    .map(([key, messages]) => ({ match: VERTEX_ERROR_KEY.exec(key), messages }))
    .filter(({ match }) => match !== null)
    .flatMap(({ match, messages }) => {
      const index = Number(match![1]);
      return messages.map((message) => ({
        index,
        position: sentRing[index] ?? null,
        message,
      }));
    })
    .sort((a, b) => a.index - b.index);
}

export function boundaryMessages(errors: Record<string, string[]>): string[] {
  return Object.entries(errors)
    .filter(([key]) => BOUNDARY_ERROR_KEY.test(key) && !VERTEX_ERROR_KEY.test(key))
    .flatMap(([, messages]) => messages);
}
