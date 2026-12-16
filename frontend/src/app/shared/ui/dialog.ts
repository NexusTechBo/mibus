import { Dialog, DialogConfig, DialogRef } from '@angular/cdk/dialog';
import { ComponentType } from '@angular/cdk/portal';
import { inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

let nextDialogId = 0;

export function dialogTitleId(): string {
  return `${inject(DialogRef).id}-titulo`;
}

export function openPanelDialog<R, D, C>(
  dialog: Dialog,
  component: ComponentType<C>,
  data: D,
  config: Partial<DialogConfig<D, DialogRef<R, C>>> = {},
): DialogRef<R, C> {
  const id = `dialogo-${nextDialogId++}`;
  return dialog.open<R, D, C>(component, {
    id,
    data,
    ariaLabelledBy: `${id}-titulo`,
    ariaModal: true,
    autoFocus: 'first-tabbable',
    restoreFocus: true,
    hasBackdrop: true,
    backdropClass: 'cdk-overlay-dark-backdrop',
    panelClass: 'app-dialog-panel',
    width: '32rem',
    maxWidth: 'calc(100vw - 2rem)',
    maxHeight: 'calc(100dvh - 2rem)',
    ...config,
  });
}

export function dialogResult<R, C>(ref: DialogRef<R, C>): Promise<R | undefined> {
  return firstValueFrom(ref.closed);
}

export async function whileDialogLocked<T>(
  ref: Pick<DialogRef, 'disableClose'>,
  work: () => Promise<T>,
): Promise<T> {
  const previous = ref.disableClose;
  ref.disableClose = true;
  try {
    return await work();
  } finally {
    ref.disableClose = previous;
  }
}
