import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { EditConflict, mergeEdits, RELOADED_FORM_NOTICE } from './concurrency';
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

describe('EditConflict', () => {
  interface Item {
    id: string;
    version: number;
    name: string;
  }

  it('reset adopta el registro guardado como base y reload usa la combinación indicada', async () => {
    const model = signal({ name: '' });
    const merge = vi.fn((_original: { name: string }, edited: { name: string }) => edited);
    const latest: Item = { id: 'a', version: 3, name: 'Nuevo' };
    const conflict = new EditConflict<Item, { name: string }>(
      null,
      model,
      (item) => ({ name: item.name }),
      () => Promise.resolve(latest),
      merge,
    );
    conflict.reset({ id: 'a', version: 2, name: 'Base' });
    expect(model()).toEqual({ name: 'Base' });
    expect(conflict.baseline()).toEqual({ name: 'Base' });
    model.set({ name: 'Editado' });
    await conflict.reload();
    expect(merge).toHaveBeenCalledWith({ name: 'Base' }, { name: 'Editado' }, { name: 'Nuevo' });
    expect(model()).toEqual({ name: 'Editado' });
    expect(conflict.baseline()).toEqual({ name: 'Nuevo' });
    expect(conflict.record()).toBe(latest);
    expect(conflict.notice()).toBe(RELOADED_FORM_NOTICE);
  });
});
