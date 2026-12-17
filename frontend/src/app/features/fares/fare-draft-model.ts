import { FareCalculation } from '../../api/models/fare-calculation';
import { FareCategoryInput } from '../../api/models/fare-category-input';
import { FareRuleInput } from '../../api/models/fare-rule-input';
import { FareTableResponse } from '../../api/models/fare-table-response';
import { PassengerCategory } from '../../api/models/passenger-category';
import { UpdateFareTableRequest } from '../../api/models/update-fare-table-request';
import { isoToLaPazLocal, laPazLocalToIso } from '../../shared/format/date-time';
import { formatBs } from '../../shared/format/money';
import { mergeEdits } from '../../shared/forms/concurrency';
import { CATEGORY_LABELS } from './fare-labels';

export const FARE_CATEGORIES: readonly PassengerCategory[] = ['General', 'Student', 'Senior'];
export type DiscountableCategory = Exclude<PassengerCategory, 'General'>;
export const DISCOUNTABLE_CATEGORIES: readonly DiscountableCategory[] = ['Student', 'Senior'];

export const MIN_AMOUNT_CENTS = 1;
export const MAX_AMOUNT_CENTS = 10_000;
export const MIN_DISCOUNT_PERCENT = 1;
export const MAX_DISCOUNT_PERCENT = 100;
export const MAX_SCHEDULE_DAYS = 366;
export const DEFAULT_EFFECTIVE_TIME = '00:00';
const ROUNDING_STEP_CENTS = 10;
const DAY_MS = 24 * 60 * 60 * 1000;

export interface FareZone {
  id: string;
  name: string;
}

export type SegmentAmounts = Record<PassengerCategory, number | null>;

export interface DraftSegment {
  key: string;
  originZoneId: string;
  destinationZoneId: string;
  amounts: SegmentAmounts;
}

export interface CategorySetting {
  calculation: string;
  discountPercent: number | null;
}

export type EffectiveMode = 'onPublish' | 'scheduled';

export interface DraftModel {
  zones: FareZone[];
  segments: DraftSegment[];
  categories: Record<DiscountableCategory, CategorySetting>;
  effectiveMode: string;
  effectiveDate: string;
  effectiveTime: string;
}

export function segmentKey(firstZoneId: string, secondZoneId: string): string {
  return firstZoneId <= secondZoneId
    ? `${firstZoneId}|${secondZoneId}`
    : `${secondZoneId}|${firstZoneId}`;
}

function zonesOfKey(key: string): [string, string] {
  const [first, second] = key.split('|');
  return [first, second ?? first];
}

export function cellKey(key: string, category: PassengerCategory): string {
  return `${key}:${category}`;
}

export function segmentLabel(origin: FareZone, destination: FareZone): string {
  return origin.id === destination.id
    ? `Dentro de ${origin.name}`
    : `${origin.name} ↔ ${destination.name}`;
}

export function segmentLabelIn(model: DraftModel, segment: DraftSegment): string {
  const zoneById = new Map(model.zones.map((zone) => [zone.id, zone]));
  const origin = zoneById.get(segment.originZoneId) ?? { id: segment.originZoneId, name: '?' };
  const destination = zoneById.get(segment.destinationZoneId) ?? {
    id: segment.destinationZoneId,
    name: '?',
  };
  return segmentLabel(origin, destination);
}

function emptyAmounts(): SegmentAmounts {
  return { General: null, Student: null, Senior: null };
}

function fixedSetting(): CategorySetting {
  return { calculation: 'FixedAmount', discountPercent: null };
}

export function emptyDraft(): DraftModel {
  return {
    zones: [],
    segments: [],
    categories: { Student: fixedSetting(), Senior: fixedSetting() },
    effectiveMode: 'onPublish',
    effectiveDate: '',
    effectiveTime: DEFAULT_EFFECTIVE_TIME,
  };
}

function compareZones(a: FareZone, b: FareZone): number {
  return a.name.localeCompare(b.name, 'es') || a.id.localeCompare(b.id);
}

export function normalizeDraft(model: DraftModel): DraftModel {
  const unique = new Map<string, FareZone>();
  for (const zone of model.zones) {
    if (!unique.has(zone.id)) {
      unique.set(zone.id, zone);
    }
  }
  const zones = [...unique.values()].sort(compareZones);
  const order = new Map(zones.map((zone, index) => [zone.id, index]));
  const position = (zoneId: string) => order.get(zoneId) ?? Number.MAX_SAFE_INTEGER;
  const segments = model.segments
    .map((segment) => {
      const [first, second] = zonesOfKey(segment.key);
      const [originZoneId, destinationZoneId] =
        position(first) <= position(second) ? [first, second] : [second, first];
      return { ...segment, originZoneId, destinationZoneId };
    })
    .sort(
      (a, b) =>
        position(a.originZoneId) - position(b.originZoneId) ||
        position(a.destinationZoneId) - position(b.destinationZoneId) ||
        a.key.localeCompare(b.key),
    );
  return { ...model, zones, segments };
}

export function toDraftModel(table: FareTableResponse): DraftModel {
  const zones = new Map<string, FareZone>();
  const segments = new Map<string, DraftSegment>();
  for (const rule of table.rules) {
    zones.set(rule.originZoneId, { id: rule.originZoneId, name: rule.originZoneName });
    zones.set(rule.destinationZoneId, {
      id: rule.destinationZoneId,
      name: rule.destinationZoneName,
    });
    const key = segmentKey(rule.originZoneId, rule.destinationZoneId);
    const segment = segments.get(key) ?? {
      key,
      originZoneId: rule.originZoneId,
      destinationZoneId: rule.destinationZoneId,
      amounts: emptyAmounts(),
    };
    segment.amounts[rule.category] = rule.amountCents;
    segments.set(key, segment);
  }
  const categories = { Student: fixedSetting(), Senior: fixedSetting() };
  for (const category of table.categories) {
    if (category.category !== 'General') {
      categories[category.category] = {
        calculation: category.calculation,
        discountPercent:
          category.calculation === 'DiscountPercent' ? category.discountPercent : null,
      };
    }
  }
  const local = isoToLaPazLocal(table.effectiveFrom);
  return normalizeDraft({
    zones: [...zones.values()],
    segments: [...segments.values()],
    categories,
    effectiveMode: local ? 'scheduled' : 'onPublish',
    effectiveDate: local?.date ?? '',
    effectiveTime: local?.time ?? DEFAULT_EFFECTIVE_TIME,
  });
}

function hasSegment(model: DraftModel, key: string): boolean {
  return model.segments.some((segment) => segment.key === key);
}

function newSegment(key: string): DraftSegment {
  const [originZoneId, destinationZoneId] = zonesOfKey(key);
  return { key, originZoneId, destinationZoneId, amounts: emptyAmounts() };
}

export function addZone(model: DraftModel, zone: FareZone): DraftModel {
  if (model.zones.some((item) => item.id === zone.id)) {
    return model;
  }
  const zones = [...model.zones, zone];
  const added = zones
    .map((other) => segmentKey(zone.id, other.id))
    .filter((key) => !hasSegment(model, key))
    .map(newSegment);
  return normalizeDraft({ ...model, zones, segments: [...model.segments, ...added] });
}

export function removeZone(model: DraftModel, zoneId: string): DraftModel {
  return normalizeDraft({
    ...model,
    zones: model.zones.filter((zone) => zone.id !== zoneId),
    segments: model.segments.filter(
      (segment) => segment.originZoneId !== zoneId && segment.destinationZoneId !== zoneId,
    ),
  });
}

export function removeSegment(model: DraftModel, key: string): DraftModel {
  return { ...model, segments: model.segments.filter((segment) => segment.key !== key) };
}

function missingKeys(model: DraftModel): string[] {
  const keys: string[] = [];
  model.zones.forEach((zone, index) => {
    for (const other of model.zones.slice(index)) {
      const key = segmentKey(zone.id, other.id);
      if (!hasSegment(model, key)) {
        keys.push(key);
      }
    }
  });
  return keys;
}

export function missingSegmentCount(model: DraftModel): number {
  return missingKeys(model).length;
}

export function restoreSegments(model: DraftModel): DraftModel {
  const missing = missingKeys(model);
  return missing.length === 0
    ? model
    : normalizeDraft({ ...model, segments: [...model.segments, ...missing.map(newSegment)] });
}

export function setAmount(
  model: DraftModel,
  key: string,
  category: PassengerCategory,
  value: number | null,
): DraftModel {
  return {
    ...model,
    segments: model.segments.map((segment) =>
      segment.key === key
        ? { ...segment, amounts: { ...segment.amounts, [category]: value } }
        : segment,
    ),
  };
}

export function applyDiscount(generalCents: number, discountPercent: number): number {
  const hundredthsOfCent = generalCents * (100 - discountPercent);
  const unit = 100 * ROUNDING_STEP_CENTS;
  return Math.floor((hundredthsOfCent + unit / 2) / unit) * ROUNDING_STEP_CENTS;
}

export function isDiscount(model: DraftModel, category: PassengerCategory): boolean {
  return category !== 'General' && model.categories[category].calculation === 'DiscountPercent';
}

function validDiscount(percent: number | null): percent is number {
  return (
    percent !== null &&
    Number.isInteger(percent) &&
    percent >= MIN_DISCOUNT_PERCENT &&
    percent <= MAX_DISCOUNT_PERCENT
  );
}

function validAmount(amount: number | null): amount is number {
  return (
    amount !== null &&
    Number.isInteger(amount) &&
    amount >= MIN_AMOUNT_CENTS &&
    amount <= MAX_AMOUNT_CENTS
  );
}

export function amountError(amount: number | null): string | null {
  if (amount === null) {
    return null;
  }
  if (Number.isNaN(amount)) {
    return 'Escriba un monto válido, por ejemplo 3,50.';
  }
  return validAmount(amount)
    ? null
    : `El monto debe ser de ${formatBs(MIN_AMOUNT_CENTS)} a ${formatBs(MAX_AMOUNT_CENTS)}.`;
}

export function localCellErrors(model: DraftModel): Record<string, string> {
  const errors: Record<string, string> = {};
  for (const segment of model.segments) {
    for (const category of FARE_CATEGORIES) {
      if (isDiscount(model, category)) {
        continue;
      }
      const message = amountError(segment.amounts[category]);
      if (message) {
        errors[cellKey(segment.key, category)] = message;
      }
    }
  }
  return errors;
}

export function effectiveFromIso(model: DraftModel): string | null {
  return model.effectiveMode === 'scheduled'
    ? laPazLocalToIso(model.effectiveDate, model.effectiveTime || DEFAULT_EFFECTIVE_TIME)
    : null;
}

export function effectiveError(model: DraftModel, nowMs = Date.now()): string | null {
  if (model.effectiveMode !== 'scheduled') {
    return null;
  }
  if (model.effectiveDate === '') {
    return 'Elija la fecha desde la que rige la tarifa.';
  }
  const iso = effectiveFromIso(model);
  if (!iso) {
    return 'La fecha u hora no es válida.';
  }
  const at = Date.parse(iso);
  if (at <= nowMs) {
    return 'Elija una fecha y hora futuras (hora de La Paz).';
  }
  if (at > nowMs + MAX_SCHEDULE_DAYS * DAY_MS) {
    return `Solo se puede programar hasta ${MAX_SCHEDULE_DAYS} días por adelantado.`;
  }
  return null;
}

export interface RuleTarget {
  segmentKey: string;
  category: PassengerCategory;
}

export function ruleErrorTargets(model: DraftModel): RuleTarget[] {
  const categories = FARE_CATEGORIES.filter((category) => !isDiscount(model, category));
  return model.segments.flatMap((segment) =>
    categories.map((category) => ({ segmentKey: segment.key, category })),
  );
}

export function toUpdateRequest(model: DraftModel, rowVersion: number): UpdateFareTableRequest {
  const segments = new Map(model.segments.map((segment) => [segment.key, segment]));
  const categories: FareCategoryInput[] = FARE_CATEGORIES.map((category) =>
    category === 'General'
      ? { category, calculation: 'FixedAmount', discountPercent: null }
      : {
          category,
          calculation: model.categories[category].calculation as FareCalculation,
          discountPercent: isDiscount(model, category)
            ? model.categories[category].discountPercent
            : null,
        },
  );
  const rules: FareRuleInput[] = ruleErrorTargets(model).map((target) => {
    const segment = segments.get(target.segmentKey)!;
    return {
      originZoneId: segment.originZoneId,
      destinationZoneId: segment.destinationZoneId,
      category: target.category,
      amountCents: segment.amounts[target.category],
    };
  });
  return { categories, rules, rowVersion, effectiveFrom: effectiveFromIso(model) };
}

export interface DraftErrors {
  cells: Record<string, string>;
  segments: Record<string, string>;
  categories: Partial<Record<DiscountableCategory, string>>;
  effectiveFrom: string | null;
  general: string[];
}

const RULE_ERROR_KEY = /^rules\[(\d+)\](?:\.(\w+))?$/i;
const CATEGORY_ERROR_KEY = /^categories\[(\d+)\](?:\.(\w+))?$/i;

export function draftErrors(errors: Record<string, string[]>, model: DraftModel): DraftErrors {
  const targets = ruleErrorTargets(model);
  const result: DraftErrors = {
    cells: {},
    segments: {},
    categories: {},
    effectiveFrom: null,
    general: [],
  };
  for (const [key, messages] of Object.entries(errors)) {
    const message = messages.join(' ');
    const rule = RULE_ERROR_KEY.exec(key);
    const target = rule ? targets[Number(rule[1])] : undefined;
    if (rule && target) {
      if (rule[2]?.toLowerCase() === 'amountcents') {
        result.cells[cellKey(target.segmentKey, target.category)] = message;
      } else {
        result.segments[target.segmentKey] ??= message;
      }
      continue;
    }
    const category = CATEGORY_ERROR_KEY.exec(key);
    const categoryName = category ? FARE_CATEGORIES[Number(category[1])] : undefined;
    if (categoryName && categoryName !== 'General') {
      result.categories[categoryName] = message;
      continue;
    }
    if (key.toLowerCase() === 'effectivefrom') {
      result.effectiveFrom = message;
      continue;
    }
    result.general.push(...messages);
  }
  return result;
}

const REMOVED = Symbol('removed');
const ZONE_PREFIX = 'zone:';
const SEGMENT_PREFIX = 'seg:';
const CATEGORY_PREFIX = 'cat:';

export function flattenDraft(model: DraftModel): Record<string, unknown> {
  const flat: Record<string, unknown> = {
    effectiveMode: model.effectiveMode,
    effectiveDate: model.effectiveDate,
    effectiveTime: model.effectiveTime,
  };
  for (const zone of model.zones) {
    flat[`${ZONE_PREFIX}${zone.id}`] = zone.name;
  }
  for (const segment of model.segments) {
    for (const category of FARE_CATEGORIES) {
      flat[`${SEGMENT_PREFIX}${cellKey(segment.key, category)}`] = segment.amounts[category];
    }
  }
  for (const category of DISCOUNTABLE_CATEGORIES) {
    const setting = model.categories[category];
    flat[`${CATEGORY_PREFIX}${category}:calculation`] = setting.calculation;
    flat[`${CATEGORY_PREFIX}${category}:discountPercent`] = setting.discountPercent;
  }
  return flat;
}

export function unflattenDraft(
  flat: Record<string, unknown>,
  zoneNames: ReadonlyMap<string, string> = new Map(),
): DraftModel {
  const model = emptyDraft();
  const zones = new Map<string, FareZone>();
  const segments = new Map<string, DraftSegment>();
  for (const [key, value] of Object.entries(flat)) {
    if (key.startsWith(ZONE_PREFIX)) {
      const id = key.slice(ZONE_PREFIX.length);
      zones.set(id, { id, name: String(value) });
    } else if (key.startsWith(SEGMENT_PREFIX)) {
      const rest = key.slice(SEGMENT_PREFIX.length);
      const separator = rest.lastIndexOf(':');
      const segment = rest.slice(0, separator);
      const category = rest.slice(separator + 1) as PassengerCategory;
      const draft = segments.get(segment) ?? newSegment(segment);
      draft.amounts[category] = value as number | null;
      segments.set(segment, draft);
    } else if (key.startsWith(CATEGORY_PREFIX)) {
      const [category, field] = key.slice(CATEGORY_PREFIX.length).split(':') as [
        DiscountableCategory,
        string,
      ];
      const setting = model.categories[category];
      model.categories[category] =
        field === 'calculation'
          ? { ...setting, calculation: String(value) }
          : { ...setting, discountPercent: value as number | null };
    } else if (key === 'effectiveMode' || key === 'effectiveDate' || key === 'effectiveTime') {
      model[key] = String(value ?? '');
    }
  }
  for (const segment of segments.values()) {
    for (const zoneId of zonesOfKey(segment.key)) {
      if (!zones.has(zoneId)) {
        zones.set(zoneId, { id: zoneId, name: zoneNames.get(zoneId) ?? '?' });
      }
    }
  }
  return normalizeDraft({ ...model, zones: [...zones.values()], segments: [...segments.values()] });
}

function touchesRemovedZone(key: string, removedZones: ReadonlySet<string>): boolean {
  if (key.startsWith(ZONE_PREFIX)) {
    return removedZones.has(key.slice(ZONE_PREFIX.length));
  }
  if (!key.startsWith(SEGMENT_PREFIX)) {
    return false;
  }
  const rest = key.slice(SEGMENT_PREFIX.length);
  return zonesOfKey(rest.slice(0, rest.lastIndexOf(':'))).some((zoneId) =>
    removedZones.has(zoneId),
  );
}

export function mergeDraft(
  original: DraftModel,
  edited: DraftModel,
  latest: DraftModel,
): DraftModel {
  const base = flattenDraft(original);
  const mine = flattenDraft(edited);
  for (const key of Object.keys(base)) {
    if (!(key in mine)) {
      mine[key] = REMOVED;
    }
  }
  const theirs = flattenDraft(latest);
  const merged = mergeEdits(base, mine, theirs);
  const removedZones = new Set(
    Object.keys(base)
      .filter((key) => key.startsWith(ZONE_PREFIX) && (mine[key] === REMOVED || !(key in theirs)))
      .map((key) => key.slice(ZONE_PREFIX.length)),
  );
  for (const key of Object.keys(merged)) {
    if (merged[key] === REMOVED || touchesRemovedZone(key, removedZones)) {
      delete merged[key];
    }
  }
  const names = new Map(
    [...original.zones, ...latest.zones, ...edited.zones].map((zone) => [zone.id, zone.name]),
  );
  return unflattenDraft(merged, names);
}

export function sameDraft(a: DraftModel, b: DraftModel): boolean {
  const first = flattenDraft(a);
  const second = flattenDraft(b);
  const keys = Object.keys(first);
  return (
    keys.length === Object.keys(second).length &&
    keys.every((key) => key in second && Object.is(first[key], second[key]))
  );
}

export type GeneralChangeKind = 'changed' | 'added' | 'removed';

export interface GeneralChange {
  key: string;
  label: string;
  kind: GeneralChangeKind;
  before: number | null;
  after: number | null;
}

export function generalChanges(current: DraftModel | null, next: DraftModel): GeneralChange[] {
  if (!current) {
    return [];
  }
  const previous = new Map(current.segments.map((segment) => [segment.key, segment]));
  const changes: GeneralChange[] = [];
  for (const segment of next.segments) {
    const old = previous.get(segment.key);
    const after = segment.amounts.General;
    if (!old) {
      changes.push({
        key: segment.key,
        label: segmentLabelIn(next, segment),
        kind: 'added',
        before: null,
        after,
      });
    } else if (!Object.is(old.amounts.General, after)) {
      changes.push({
        key: segment.key,
        label: segmentLabelIn(next, segment),
        kind: 'changed',
        before: old.amounts.General,
        after,
      });
    }
  }
  const kept = new Set(next.segments.map((segment) => segment.key));
  for (const segment of current.segments) {
    if (!kept.has(segment.key)) {
      changes.push({
        key: segment.key,
        label: segmentLabelIn(current, segment),
        kind: 'removed',
        before: segment.amounts.General,
        after: null,
      });
    }
  }
  return changes;
}

export function generalChangeText(change: GeneralChange): string {
  switch (change.kind) {
    case 'changed':
      return `${change.label}: ${fareText(change.before)} → ${fareText(change.after)}`;
    case 'added':
      return `${change.label}: tramo nuevo, ${fareText(change.after)}`;
    case 'removed':
      return `${change.label}: se quita (era ${fareText(change.before)})`;
  }
}

export function fareText(cents: number | null): string {
  return cents === null || !Number.isFinite(cents) ? 'Bs —' : formatBs(cents);
}

export interface PassengerRow {
  key: string;
  label: string;
  amounts: SegmentAmounts;
}

export function passengerRows(model: DraftModel): PassengerRow[] {
  return model.segments.map((segment) => {
    const general = validAmount(segment.amounts.General) ? segment.amounts.General : null;
    const amountFor = (category: DiscountableCategory): number | null => {
      if (isDiscount(model, category)) {
        const percent = model.categories[category].discountPercent;
        return general !== null && validDiscount(percent) ? applyDiscount(general, percent) : null;
      }
      const amount = segment.amounts[category];
      return validAmount(amount) ? amount : null;
    };
    return {
      key: segment.key,
      label: segmentLabelIn(model, segment),
      amounts: { General: general, Student: amountFor('Student'), Senior: amountFor('Senior') },
    };
  });
}

export function discountNotes(model: DraftModel): string[] {
  return DISCOUNTABLE_CATEGORIES.flatMap((category) => {
    const percent = model.categories[category].discountPercent;
    return isDiscount(model, category) && validDiscount(percent)
      ? [`${CATEGORY_LABELS[category]}: ${percent} % menos que la General.`]
      : [];
  });
}
