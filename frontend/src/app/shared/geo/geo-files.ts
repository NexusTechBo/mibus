import { LngLat } from '../map/geojson';
import { closeRing, openRing } from './geo-measure';

export const MAX_GEO_FILE_BYTES = 10 * 1024 * 1024;
export const MAX_GEO_CANDIDATES = 200;

export type GeoCandidateKind = 'polygon' | 'line';

export type GeoFormat = 'geojson' | 'kml' | 'gpx';

export interface GeoCandidate {
  kind: GeoCandidateKind;
  name: string;
  coordinates: LngLat[];
}

export interface GeoFileResult {
  candidates: GeoCandidate[];
  warnings: string[];
}

export interface GeoFileOptions {
  kinds: readonly GeoCandidateKind[];
}

export type GeoFile = Pick<File, 'name' | 'size' | 'text'>;

export class GeoFileError extends Error {}

export const GEO_FILE_ACCEPT: Record<GeoCandidateKind, string> = {
  polygon: '.kml,.geojson,.json',
  line: '.kml,.gpx,.geojson,.json',
};

const KIND_NAMES: Record<GeoCandidateKind, string> = { polygon: 'polígonos', line: 'recorridos' };
const KIND_LABELS: Record<GeoCandidateKind, string> = { polygon: 'Polígono', line: 'Recorrido' };
const NAME_PROPERTIES = ['name', 'nombre', 'Name', 'NAME', 'Nombre'];
const WGS84_CRS = /CRS84$|EPSG:{1,2}4326$/i;
const BOLIVIA = { minLng: -70, maxLng: -57, minLat: -23, maxLat: -9 };

export const WGS84_MESSAGE =
  'Las coordenadas del archivo no son longitud y latitud. Use coordenadas WGS84 (EPSG:4326): expórtelo de nuevo en ese sistema.';
export const OUTSIDE_BOLIVIA_MESSAGE =
  'Las coordenadas del archivo caen fuera de Bolivia. Revise que sean longitud y latitud WGS84 (EPSG:4326).';
export const SWAPPED_MESSAGE =
  'Las coordenadas del archivo caen fuera de Bolivia: la latitud y la longitud parecen invertidas. Corríjalas en el archivo y vuelva a importarlo.';

function candidatesName(kinds: readonly GeoCandidateKind[]): string {
  return kinds.length === 1 ? KIND_NAMES[kinds[0]] : 'elementos';
}

export function tooManyCandidatesMessage(kinds: readonly GeoCandidateKind[]): string {
  return `El archivo tiene más de ${MAX_GEO_CANDIDATES} ${candidatesName(kinds)}: se tomaron los primeros ${MAX_GEO_CANDIDATES}.`;
}

export const TOO_MANY_CANDIDATES_MESSAGE = tooManyCandidatesMessage(['polygon']);

export function unsupportedFormatMessage(kinds: readonly GeoCandidateKind[]): string {
  return kinds.includes('line')
    ? 'Use un archivo KML, GPX o GeoJSON (.kml, .gpx, .geojson o .json).'
    : 'Use un archivo KML o GeoJSON (.kml, .geojson o .json).';
}

export function detectFormat(fileName: string, text: string): GeoFormat | null {
  const extension = fileName.toLowerCase().split('.').pop() ?? '';
  if (extension === 'kml') {
    return 'kml';
  }
  if (extension === 'gpx') {
    return 'gpx';
  }
  if (extension === 'geojson' || extension === 'json') {
    return 'geojson';
  }
  const start = text.trimStart().charAt(0);
  if (start === '<') {
    return /<(?:\w+:)?gpx[\s>]/.test(text) ? 'gpx' : 'kml';
  }
  return start === '{' ? 'geojson' : null;
}

type PositionCheck = LngLat | 'invalid' | 'projected';

function toPosition(value: unknown): PositionCheck {
  if (!Array.isArray(value) || value.length < 2) {
    return 'invalid';
  }
  const [lng, lat] = value;
  if (
    typeof lng !== 'number' ||
    typeof lat !== 'number' ||
    !Number.isFinite(lng) ||
    !Number.isFinite(lat)
  ) {
    return 'invalid';
  }
  return Math.abs(lng) <= 180 && Math.abs(lat) <= 90 ? [lng, lat] : 'projected';
}

function inBolivia([lng, lat]: LngLat): boolean {
  return (
    lng >= BOLIVIA.minLng && lng <= BOLIVIA.maxLng && lat >= BOLIVIA.minLat && lat <= BOLIVIA.maxLat
  );
}

export function locationWarning(candidates: readonly GeoCandidate[]): string | null {
  const positions = candidates.flatMap((candidate) => candidate.coordinates);
  if (positions.length === 0 || positions.some(inBolivia)) {
    return null;
  }
  return positions.every(([lng, lat]) => inBolivia([lat, lng]))
    ? SWAPPED_MESSAGE
    : OUTSIDE_BOLIVIA_MESSAGE;
}

function withoutConsecutiveDuplicates(positions: readonly LngLat[]): LngLat[] {
  return positions.filter(
    (position, index) =>
      index === 0 ||
      position[0] !== positions[index - 1][0] ||
      position[1] !== positions[index - 1][1],
  );
}

class CandidateCollector {
  readonly candidates: GeoCandidate[] = [];
  readonly warnings: string[] = [];
  private readonly seen: Record<GeoCandidateKind, number> = { polygon: 0, line: 0 };
  private projected = false;
  private truncated = false;

  constructor(private readonly kinds: readonly GeoCandidateKind[]) {}

  private start(kind: GeoCandidateKind, name: string | null): string | null {
    if (!this.kinds.includes(kind)) {
      return null;
    }
    if (this.candidates.length >= MAX_GEO_CANDIDATES) {
      this.truncated = true;
      return null;
    }
    this.seen[kind]++;
    return name ?? `${KIND_LABELS[kind]} ${this.seen[kind]}`;
  }

  private validPositions(values: unknown, label: string): LngLat[] | null {
    const checked = Array.isArray(values) ? values.map(toPosition) : [];
    if (checked.includes('projected') && !checked.includes('invalid')) {
      this.projected = true;
      this.warnings.push(`Se omitió «${label}»: sus coordenadas no son longitud y latitud.`);
      return null;
    }
    if (checked.length === 0 || checked.includes('invalid')) {
      this.warnings.push(`Se omitió «${label}»: sus coordenadas no son válidas.`);
      return null;
    }
    return checked as LngLat[];
  }

  addLine(positions: unknown, name: string | null): void {
    const label = this.start('line', name);
    if (label === null) {
      return;
    }
    const valid = this.validPositions(positions, label);
    if (!valid) {
      return;
    }
    const line = withoutConsecutiveDuplicates(valid);
    if (line.length < 2) {
      this.warnings.push(`Se omitió «${label}»: tiene menos de 2 puntos distintos.`);
      return;
    }
    this.candidates.push({ kind: 'line', name: label, coordinates: line });
  }

  addPolygon(rings: unknown, name: string | null): void {
    const label = this.start('polygon', name);
    if (label === null) {
      return;
    }
    const ringList = Array.isArray(rings) ? rings : [];
    const exterior = this.validPositions(ringList[0], label);
    if (!exterior) {
      return;
    }
    const positions = closeRing(exterior);
    if (openRing(positions).length < 3) {
      this.warnings.push(`Se omitió «${label}»: tiene menos de 3 puntos.`);
      return;
    }
    const holes = ringList.length - 1;
    if (holes > 0) {
      this.warnings.push(
        `«${label}» tiene ${holes === 1 ? 'un hueco' : `${holes} huecos`}: se tomó solo el borde exterior.`,
      );
    }
    this.candidates.push({ kind: 'polygon', name: label, coordinates: positions });
  }

  result(): GeoFileResult {
    if (this.candidates.length === 0 && this.projected) {
      throw new GeoFileError(WGS84_MESSAGE);
    }
    if (this.candidates.length === 0) {
      const kinds = this.kinds.map((kind) => KIND_NAMES[kind]).join(' ni ');
      throw new GeoFileError(
        this.warnings.length > 0
          ? `El archivo no tiene ${kinds} que se puedan usar. ${this.warnings.join(' ')}`
          : `El archivo no tiene ${kinds}.`,
      );
    }
    const warnings = [...this.warnings];
    if (this.projected) {
      warnings.push(WGS84_MESSAGE);
    }
    const location = locationWarning(this.candidates);
    if (location) {
      warnings.push(location);
    }
    if (this.truncated) {
      warnings.push(tooManyCandidatesMessage(this.kinds));
    }
    return { candidates: this.candidates, warnings };
  }
}

function partName(name: string | null, index: number, total: number): string | null {
  return name !== null && total > 1 ? `${name} (${index + 1} de ${total})` : name;
}

function asRecord(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

function featureName(properties: unknown): string | null {
  const record = asRecord(properties);
  for (const key of NAME_PROPERTIES) {
    const value = record?.[key];
    if (typeof value === 'string' && value.trim() !== '') {
      return value.trim();
    }
  }
  return null;
}

function collectGeoJson(value: unknown, name: string | null, collector: CandidateCollector): void {
  const node = asRecord(value);
  if (!node) {
    return;
  }
  switch (node['type']) {
    case 'FeatureCollection':
      for (const feature of Array.isArray(node['features']) ? node['features'] : []) {
        collectGeoJson(feature, null, collector);
      }
      return;
    case 'Feature':
      collectGeoJson(node['geometry'], featureName(node['properties']), collector);
      return;
    case 'GeometryCollection': {
      const geometries = Array.isArray(node['geometries']) ? node['geometries'] : [];
      geometries.forEach((geometry, index) =>
        collectGeoJson(geometry, partName(name, index, geometries.length), collector),
      );
      return;
    }
    case 'LineString':
      collector.addLine(node['coordinates'], name);
      return;
    case 'MultiLineString': {
      const lines = Array.isArray(node['coordinates']) ? node['coordinates'] : [];
      lines.forEach((positions, index) =>
        collector.addLine(positions, partName(name, index, lines.length)),
      );
      return;
    }
    case 'Polygon':
      collector.addPolygon(node['coordinates'], name);
      return;
    case 'MultiPolygon': {
      const polygons = Array.isArray(node['coordinates']) ? node['coordinates'] : [];
      polygons.forEach((rings, index) =>
        collector.addPolygon(rings, partName(name, index, polygons.length)),
      );
      return;
    }
  }
}

function declaredCrs(value: unknown): string | null {
  const crs = asRecord(value);
  if (!crs) {
    return null;
  }
  const name = asRecord(crs['properties'])?.['name'];
  return typeof name === 'string' ? name.trim() : '';
}

function parseGeoJson(text: string, collector: CandidateCollector): void {
  let value: unknown;
  try {
    value = JSON.parse(text);
  } catch {
    throw new GeoFileError('El archivo no es un GeoJSON válido.');
  }
  const root = asRecord(value);
  if (!root || typeof root['type'] !== 'string') {
    throw new GeoFileError('El archivo no es un GeoJSON válido.');
  }
  const crs = declaredCrs(root['crs']);
  if (crs !== null && !WGS84_CRS.test(crs)) {
    throw new GeoFileError(
      `${crs === '' ? 'El GeoJSON declara otro sistema de coordenadas.' : `El GeoJSON declara el sistema de coordenadas ${crs}.`} ${WGS84_MESSAGE}`,
    );
  }
  collectGeoJson(value, null, collector);
}

function elementsByName(root: Document | Element, localName: string): Element[] {
  return [...root.getElementsByTagNameNS('*', localName)];
}

function childText(element: Element, localName: string): string | null {
  const child = [...element.children].find((item) => item.localName === localName);
  const text = child?.textContent?.trim();
  return text ? text : null;
}

function kmlCoordinates(text: string | null | undefined): unknown[] {
  return (text ?? '')
    .replace(/\s*,\s*/g, ',')
    .trim()
    .split(/\s+/)
    .filter((tuple) => tuple !== '')
    .map((tuple) => tuple.split(',').map((part) => (part.trim() === '' ? NaN : Number(part))));
}

function kmlRings(polygon: Element): unknown[] {
  const outer = elementsByName(polygon, 'outerBoundaryIs')[0];
  const exterior = kmlCoordinates(
    outer ? elementsByName(outer, 'coordinates')[0]?.textContent : null,
  );
  const holes = elementsByName(polygon, 'innerBoundaryIs').map((inner) =>
    kmlCoordinates(elementsByName(inner, 'coordinates')[0]?.textContent),
  );
  return [exterior, ...holes];
}

function parseXml(text: string, invalidMessage: string): Document {
  const document = new DOMParser().parseFromString(text, 'application/xml');
  if (document.getElementsByTagName('parsererror').length > 0 || !document.documentElement) {
    throw new GeoFileError(invalidMessage);
  }
  return document;
}

function parseNumber(value: string | null | undefined): number {
  return value === null || value === undefined || value.trim() === '' ? NaN : Number(value);
}

function trackCoordinates(track: Element): unknown[] {
  return elementsByName(track, 'coord').map((coord) =>
    (coord.textContent ?? '').trim().split(/\s+/).map(parseNumber),
  );
}

const KML_GEOMETRIES: Record<string, GeoCandidateKind> = {
  Polygon: 'polygon',
  LineString: 'line',
  Track: 'line',
};

function kmlGeometries(root: Document | Element, kinds: readonly GeoCandidateKind[]): Element[] {
  return elementsByName(root, '*').filter((element) => {
    const kind = KML_GEOMETRIES[element.localName];
    return kind !== undefined && kinds.includes(kind);
  });
}

function addKmlGeometry(geometry: Element, name: string | null, collector: CandidateCollector) {
  switch (geometry.localName) {
    case 'Polygon':
      collector.addPolygon(kmlRings(geometry), name);
      return;
    case 'LineString':
      collector.addLine(
        kmlCoordinates(elementsByName(geometry, 'coordinates')[0]?.textContent),
        name,
      );
      return;
    case 'Track':
      collector.addLine(trackCoordinates(geometry), name);
      return;
  }
}

function parseKml(
  text: string,
  kinds: readonly GeoCandidateKind[],
  collector: CandidateCollector,
): void {
  const document = parseXml(text, 'El archivo no es un KML válido.');
  const placemarks = elementsByName(document, 'Placemark');
  const groups =
    placemarks.length > 0
      ? placemarks.map((placemark) => ({
          name: childText(placemark, 'name'),
          geometries: kmlGeometries(placemark, kinds),
        }))
      : [{ name: null, geometries: kmlGeometries(document, kinds) }];
  for (const group of groups) {
    group.geometries.forEach((geometry, index) =>
      addKmlGeometry(geometry, partName(group.name, index, group.geometries.length), collector),
    );
  }
}

function gpxPoints(parent: Element, pointName: string): unknown[] {
  return elementsByName(parent, pointName).map((point) => [
    parseNumber(point.getAttribute('lon')),
    parseNumber(point.getAttribute('lat')),
  ]);
}

function parseGpx(text: string, collector: CandidateCollector): void {
  const document = parseXml(text, 'El archivo no es un GPX válido.');
  for (const track of elementsByName(document, 'trk')) {
    const name = childText(track, 'name');
    const segments = elementsByName(track, 'trkseg');
    segments.forEach((segment, index) =>
      collector.addLine(gpxPoints(segment, 'trkpt'), partName(name, index, segments.length)),
    );
  }
  for (const route of elementsByName(document, 'rte')) {
    collector.addLine(gpxPoints(route, 'rtept'), childText(route, 'name'));
  }
}

export function parseGeoText(
  text: string,
  fileName: string,
  options: GeoFileOptions,
): GeoFileResult {
  const collector = new CandidateCollector(options.kinds);
  const format = detectFormat(fileName, text);
  if (format === 'geojson') {
    parseGeoJson(text, collector);
  } else if (format === 'kml') {
    parseKml(text, options.kinds, collector);
  } else if (format === 'gpx' && options.kinds.includes('line')) {
    parseGpx(text, collector);
  } else {
    throw new GeoFileError(unsupportedFormatMessage(options.kinds));
  }
  return collector.result();
}

export function kmzMessage(kinds: readonly GeoCandidateKind[]): string {
  return kinds.includes('line')
    ? 'Los archivos KMZ están comprimidos: descomprímalo y elija el archivo KML que trae adentro, o exporte el recorrido como GPX.'
    : 'Los archivos KMZ están comprimidos: descomprímalo y elija el archivo KML que trae adentro.';
}

export function tooLargeMessage(kinds: readonly GeoCandidateKind[]): string {
  return kinds.includes('line')
    ? 'El archivo pesa más de 10 MB. Exporte solo el recorrido que necesita o simplifíquelo con menos puntos.'
    : 'El archivo pesa más de 10 MB. Exporte solo la zona que necesita o simplifique el límite.';
}

export async function readGeoFile(file: GeoFile, options: GeoFileOptions): Promise<GeoFileResult> {
  if (file.name.toLowerCase().endsWith('.kmz')) {
    throw new GeoFileError(kmzMessage(options.kinds));
  }
  if (file.size > MAX_GEO_FILE_BYTES) {
    throw new GeoFileError(tooLargeMessage(options.kinds));
  }
  return parseGeoText(await file.text(), file.name, options);
}
