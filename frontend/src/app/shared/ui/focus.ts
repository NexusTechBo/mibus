import { afterNextRender, Injector } from '@angular/core';

export function focusFirstAfterRender(injector: Injector, ids: readonly string[]): void {
  afterNextRender(
    () => {
      for (const id of ids) {
        const element = document.getElementById(id);
        if (element) {
          element.focus();
          return;
        }
      }
    },
    { injector },
  );
}
