import { HttpErrorResponse } from '@angular/common/http';
import { mergeEdits } from './concurrency';
import { isConcurrencyConflict } from './problem-details';

describe('mergeEdits', () => {
  it('conserva lo que cambió el usuario y toma el resto de la versión actual', () => {
    const original = { name: 'Ana', phone: '700', ci: '1' };
    const edited = { name: 'Ana María', phone: '700', ci: '1' };
    const latest = { name: 'Ana', phone: '799', ci: '2' };
    expect(mergeEdits(original, edited, latest)).toEqual({
      name: 'Ana María',
      phone: '799',
      ci: '2',
    });
  });
});

describe('isConcurrencyConflict', () => {
  it('reconoce solo el 409 concurrency-conflict', () => {
    const conflict = new HttpErrorResponse({
      status: 409,
      error: { type: 'concurrency-conflict', detail: 'Otro usuario modificó este registro.' },
    });
    const duplicate = new HttpErrorResponse({ status: 409, error: { type: 'duplicate' } });
    expect(isConcurrencyConflict(conflict)).toBe(true);
    expect(isConcurrencyConflict(duplicate)).toBe(false);
    expect(isConcurrencyConflict(new Error('x'))).toBe(false);
  });
});
