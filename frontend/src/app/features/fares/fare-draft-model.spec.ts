import {
  fareRule,
  fareTable,
  ZONE_CBBA,
  ZONE_QUILLA,
  ZONE_SACABA,
} from '../../testing/panel-testing';
import {
  addZone,
  applyDiscount,
  discountNotes,
  DraftModel,
  draftErrors,
  effectiveError,
  flattenDraft,
  generalChanges,
  generalChangeText,
  mergeDraft,
  missingSegmentCount,
  passengerRows,
  removeSegment,
  removeZone,
  restoreSegments,
  ruleErrorTargets,
  sameDraft,
  segmentKey,
  segmentLabel,
  setAmount,
  toDraftModel,
  toUpdateRequest,
  unflattenDraft,
} from './fare-draft-model';

const CBBA = segmentKey(ZONE_CBBA.id, ZONE_CBBA.id);
const CBBA_QUILLA = segmentKey(ZONE_CBBA.id, ZONE_QUILLA.id);
const QUILLA = segmentKey(ZONE_QUILLA.id, ZONE_QUILLA.id);

function draft(): DraftModel {
  return toDraftModel(fareTable());
}

describe('segmentKey y segmentLabel', () => {
  it('el tramo es simétrico', () => {
    expect(segmentKey('b', 'a')).toBe(segmentKey('a', 'b'));
    expect(segmentKey('a', 'a')).toBe('a|a');
  });

  it('nombra el tramo dentro de una zona o entre dos', () => {
    expect(segmentLabel(ZONE_CBBA, ZONE_CBBA)).toBe('Dentro de Cochabamba');
    expect(segmentLabel(ZONE_CBBA, ZONE_QUILLA)).toBe('Cochabamba ↔ Quillacollo');
  });
});

describe('applyDiscount', () => {
  it('replica la aritmética entera del backend: redondea a 10 centavos, la mitad hacia arriba', () => {
    expect(applyDiscount(290, 50)).toBe(150);
    expect(applyDiscount(300, 33)).toBe(200);
    expect(applyDiscount(300, 50)).toBe(150);
    expect(applyDiscount(250, 10)).toBe(230);
    expect(applyDiscount(300, 100)).toBe(0);
    expect(applyDiscount(400, 1)).toBe(400);
  });
});

describe('toDraftModel', () => {
  it('agrupa las reglas en tramos con sus categorías', () => {
    const model = draft();
    expect(model.zones.map((zone) => zone.name)).toEqual(['Cochabamba', 'Quillacollo']);
    expect(model.segments.map((segment) => segment.key)).toEqual([CBBA, CBBA_QUILLA, QUILLA]);
    expect(model.segments[0].amounts).toEqual({ General: 300, Student: 200, Senior: null });
    expect(model.categories.Senior).toEqual({
      calculation: 'DiscountPercent',
      discountPercent: 50,
    });
    expect(model.effectiveMode).toBe('onPublish');
  });

  it('acepta los tramos guardados en cualquier orden de zonas', () => {
    const model = toDraftModel(
      fareTable({ rules: [fareRule(ZONE_QUILLA, ZONE_CBBA, 'General', 400)] }),
    );
    expect(model.segments).toEqual([
      {
        key: CBBA_QUILLA,
        originZoneId: ZONE_CBBA.id,
        destinationZoneId: ZONE_QUILLA.id,
        amounts: { General: 400, Student: null, Senior: null },
      },
    ]);
  });

  it('pasa la vigencia a fecha y hora de La Paz', () => {
    const model = toDraftModel(fareTable({ effectiveFrom: '2027-01-01T04:00:00Z' }));
    expect(model.effectiveMode).toBe('scheduled');
    expect(model.effectiveDate).toBe('2027-01-01');
    expect(model.effectiveTime).toBe('00:00');
  });
});

describe('zonas y tramos', () => {
  it('agregar una zona genera sus pares y quitarla los quita', () => {
    const added = addZone(draft(), ZONE_SACABA);
    expect(added.segments.map((segment) => segment.key)).toEqual([
      CBBA,
      CBBA_QUILLA,
      segmentKey(ZONE_CBBA.id, ZONE_SACABA.id),
      QUILLA,
      segmentKey(ZONE_QUILLA.id, ZONE_SACABA.id),
      segmentKey(ZONE_SACABA.id, ZONE_SACABA.id),
    ]);
    const removed = removeZone(added, ZONE_QUILLA.id);
    expect(removed.zones.map((zone) => zone.id)).toEqual([ZONE_CBBA.id, ZONE_SACABA.id]);
    expect(removed.segments.map((segment) => segment.key)).toEqual([
      CBBA,
      segmentKey(ZONE_CBBA.id, ZONE_SACABA.id),
      segmentKey(ZONE_SACABA.id, ZONE_SACABA.id),
    ]);
  });

  it('restaurar vuelve a agregar los tramos quitados, vacíos', () => {
    const without = removeSegment(draft(), CBBA_QUILLA);
    expect(missingSegmentCount(without)).toBe(1);
    const restored = restoreSegments(without);
    expect(missingSegmentCount(restored)).toBe(0);
    expect(restored.segments[1]).toMatchObject({
      key: CBBA_QUILLA,
      amounts: { General: null, Student: null, Senior: null },
    });
  });
});

describe('toUpdateRequest', () => {
  it('no envía montos de las categorías con descuento y manda null en lo que está por definir', () => {
    const request = toUpdateRequest(draft(), 11);
    expect(request.rowVersion).toBe(11);
    expect(request.effectiveFrom).toBeNull();
    expect(request.categories).toEqual([
      { category: 'General', calculation: 'FixedAmount', discountPercent: null },
      { category: 'Student', calculation: 'FixedAmount', discountPercent: null },
      { category: 'Senior', calculation: 'DiscountPercent', discountPercent: 50 },
    ]);
    expect(request.rules.some((rule) => rule.category === 'Senior')).toBe(false);
    expect(request.rules).toContainEqual({
      originZoneId: ZONE_CBBA.id,
      destinationZoneId: ZONE_QUILLA.id,
      category: 'Student',
      amountCents: null,
    });
    expect(request.rules).toHaveLength(6);
  });

  it('envía la vigencia programada en UTC', () => {
    const model = { ...draft(), effectiveMode: 'scheduled', effectiveDate: '2027-02-01' };
    expect(toUpdateRequest(model, 1).effectiveFrom).toBe('2027-02-01T04:00:00.000Z');
  });
});

describe('effectiveError', () => {
  const now = Date.parse('2026-12-16T12:00:00Z');
  const scheduled = (effectiveDate: string, effectiveTime = '00:00') => ({
    ...draft(),
    effectiveMode: 'scheduled',
    effectiveDate,
    effectiveTime,
  });

  it('pide una fecha futura y como máximo a 366 días', () => {
    expect(effectiveError(draft(), now)).toBeNull();
    expect(effectiveError(scheduled(''), now)).toContain('Elija la fecha');
    expect(effectiveError(scheduled('2026-12-16', '07:59'), now)).toContain('futuras');
    expect(effectiveError(scheduled('2026-12-16', '08:01'), now)).toBeNull();
    expect(effectiveError(scheduled('2027-12-18'), now)).toContain('366 días');
  });
});

describe('errores del backend', () => {
  it('lleva rules[i] y categories[i] a su celda según el orden enviado', () => {
    const model = draft();
    const targets = ruleErrorTargets(model);
    expect(targets[3]).toEqual({ segmentKey: CBBA_QUILLA, category: 'Student' });
    const errors = draftErrors(
      {
        'rules[3].amountCents': ['El monto debe ser mayor a cero.'],
        'rules[4].originZoneId': ['La zona seleccionada no existe o está archivada.'],
        'categories[2].discountPercent': ['El descuento debe estar entre 1 % y 100 %.'],
        effectiveFrom: ['Fecha inválida.'],
        rules: ['Hay tramos repetidos.'],
      },
      model,
    );
    expect(errors.cells).toEqual({ [`${CBBA_QUILLA}:Student`]: 'El monto debe ser mayor a cero.' });
    expect(errors.segments).toEqual({
      [QUILLA]: 'La zona seleccionada no existe o está archivada.',
    });
    expect(errors.categories).toEqual({ Senior: 'El descuento debe estar entre 1 % y 100 %.' });
    expect(errors.effectiveFrom).toBe('Fecha inválida.');
    expect(errors.general).toEqual(['Hay tramos repetidos.']);
  });
});

describe('mergeDraft', () => {
  it('combina por celda: conserva lo del usuario y toma lo demás de la versión actual', () => {
    const original = draft();
    const edited = setAmount(original, CBBA, 'General', 350);
    const latest = setAmount(setAmount(original, QUILLA, 'General', 250), CBBA, 'Student', 180);
    const merged = mergeDraft(original, edited, latest);
    const byKey = new Map(merged.segments.map((segment) => [segment.key, segment.amounts]));
    expect(byKey.get(CBBA)).toEqual({ General: 350, Student: 180, Senior: null });
    expect(byKey.get(QUILLA)?.General).toBe(250);
  });

  it('respeta un tramo agregado o quitado de cada lado', () => {
    const original = draft();
    const edited = addZone(removeSegment(original, CBBA_QUILLA), ZONE_SACABA);
    const latest = toDraftModel(
      fareTable({
        rules: [
          ...fareTable().rules.filter(
            (rule) =>
              !(rule.originZoneId === ZONE_QUILLA.id && rule.destinationZoneId === ZONE_QUILLA.id),
          ),
          fareRule(ZONE_CBBA, ZONE_CBBA, 'Senior', 100),
          fareRule(ZONE_QUILLA, { id: 'zona-tiquipaya', name: 'Tiquipaya' }, 'General', 500),
        ],
      }),
    );
    const merged = mergeDraft(original, edited, latest);
    const keys = merged.segments.map((segment) => segment.key);
    expect(keys).not.toContain(CBBA_QUILLA);
    expect(keys).not.toContain(QUILLA);
    expect(keys).toContain(segmentKey(ZONE_SACABA.id, ZONE_SACABA.id));
    expect(keys).toContain(segmentKey(ZONE_QUILLA.id, 'zona-tiquipaya'));
    expect(merged.zones.map((zone) => zone.name)).toEqual([
      'Cochabamba',
      'Quillacollo',
      'Sacaba',
      'Tiquipaya',
    ]);
  });

  it('una zona quitada por el usuario no vuelve con los tramos que agregó el otro lado', () => {
    const original = addZone(
      toDraftModel(fareTable({ rules: [fareRule(ZONE_CBBA, ZONE_CBBA, 'General', 300)] })),
      ZONE_SACABA,
    );
    const edited = removeZone(original, ZONE_SACABA.id);
    const latest = addZone(original, ZONE_QUILLA);
    const merged = mergeDraft(original, edited, latest);
    expect(merged.zones.map((zone) => zone.name)).toEqual(['Cochabamba', 'Quillacollo']);
    expect(merged.segments.map((segment) => segment.key)).toEqual([CBBA, CBBA_QUILLA, QUILLA]);
  });

  it('una zona quitada por el otro lado no vuelve con los tramos que agregó el usuario', () => {
    const original = addZone(
      toDraftModel(fareTable({ rules: [fareRule(ZONE_CBBA, ZONE_CBBA, 'General', 300)] })),
      ZONE_SACABA,
    );
    const edited = addZone(original, ZONE_QUILLA);
    const latest = removeZone(original, ZONE_SACABA.id);
    const merged = mergeDraft(original, edited, latest);
    expect(merged.zones.map((zone) => zone.name)).toEqual(['Cochabamba', 'Quillacollo']);
    expect(merged.segments.map((segment) => segment.key)).toEqual([CBBA, CBBA_QUILLA, QUILLA]);
  });

  it('aplanar y volver a armar deja el mismo borrador', () => {
    const model = addZone(draft(), ZONE_SACABA);
    expect(sameDraft(unflattenDraft(flattenDraft(model)), model)).toBe(true);
    expect(sameDraft(setAmount(model, CBBA, 'General', 301), model)).toBe(false);
  });
});

describe('generalChanges', () => {
  it('compara la General con la vigente: cambios, tramos nuevos y quitados', () => {
    const current = draft();
    const next = addZone(
      setAmount(removeSegment(current, QUILLA), CBBA, 'General', 350),
      ZONE_SACABA,
    );
    const changes = generalChanges(current, setAmount(next, CBBA_QUILLA, 'Student', 999));
    expect(changes.map(generalChangeText)).toEqual([
      'Dentro de Cochabamba: Bs 3,00 → Bs 3,50',
      'Cochabamba ↔ Sacaba: tramo nuevo, Bs —',
      'Quillacollo ↔ Sacaba: tramo nuevo, Bs —',
      'Dentro de Sacaba: tramo nuevo, Bs —',
      'Dentro de Quillacollo: se quita (era Bs 2,90)',
    ]);
    expect(generalChanges(null, next)).toEqual([]);
  });
});

describe('passengerRows', () => {
  it('calcula los descuentos, muestra por definir y anota el porcentaje', () => {
    const rows = passengerRows(draft());
    expect(rows.map((row) => [row.label, row.amounts])).toEqual([
      ['Dentro de Cochabamba', { General: 300, Student: 200, Senior: 150 }],
      ['Cochabamba ↔ Quillacollo', { General: 400, Student: null, Senior: 200 }],
      ['Dentro de Quillacollo', { General: 290, Student: 150, Senior: 150 }],
    ]);
    expect(discountNotes(draft())).toEqual(['Adulto mayor: 50 % menos que la General.']);
  });
});
