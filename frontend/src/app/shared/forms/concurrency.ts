import { signal, WritableSignal } from '@angular/core';
import { isConcurrencyConflict, problemMessage } from './problem-details';

export const RELOADED_FORM_NOTICE =
  'Se cargaron los datos actuales. Se conservaron los campos que usted cambió: revíselos y guarde de nuevo.';

export const RELOADED_RECORD_NOTICE =
  'Se cargaron los datos actuales. Revíselos y vuelva a intentarlo.';

export function mergeEdits<T extends object>(original: T, edited: T, latest: T): T {
  const merged = { ...latest };
  for (const key of Object.keys(edited) as (keyof T)[]) {
    if (edited[key] !== original[key]) {
      merged[key] = edited[key];
    }
  }
  return merged;
}

export interface VersionedRecord {
  id: string;
  version: number;
}

export class EditConflict<R extends VersionedRecord, M extends object> {
  readonly record: WritableSignal<R | null>;
  readonly message = signal<string | null>(null);
  readonly notice = signal<string | null>(null);
  readonly reloading = signal(false);
  private baseline: M;

  constructor(
    initial: R | null,
    private readonly model: WritableSignal<M>,
    private readonly toModel: (record: R) => M,
    private readonly fetchLatest: (id: string) => Promise<R>,
  ) {
    this.record = signal(initial);
    this.baseline = model();
  }

  clear(): void {
    this.message.set(null);
    this.notice.set(null);
  }

  capture(error: unknown): boolean {
    if (!isConcurrencyConflict(error)) {
      return false;
    }
    this.message.set(problemMessage(error));
    return true;
  }

  async reload(): Promise<void> {
    const current = this.record();
    if (!current || this.reloading()) {
      return;
    }
    this.reloading.set(true);
    try {
      const latest = await this.fetchLatest(current.id);
      const latestModel = this.toModel(latest);
      this.model.set(mergeEdits(this.baseline, this.model(), latestModel));
      this.baseline = latestModel;
      this.record.set(latest);
      this.message.set(null);
      this.notice.set(RELOADED_FORM_NOTICE);
    } catch (error) {
      this.message.set(problemMessage(error));
    } finally {
      this.reloading.set(false);
    }
  }
}
