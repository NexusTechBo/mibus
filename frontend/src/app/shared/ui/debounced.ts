import { Signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { debounceTime, distinctUntilChanged, map } from 'rxjs';

export const SEARCH_DEBOUNCE_MS = 300;

export function debouncedSearch(source: Signal<string>, ms = SEARCH_DEBOUNCE_MS): Signal<string> {
  return toSignal(
    toObservable(source).pipe(
      map((value) => value.trim()),
      debounceTime(ms),
      distinctUntilChanged(),
    ),
    { initialValue: source().trim() },
  );
}
