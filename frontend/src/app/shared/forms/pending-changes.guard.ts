import { inject } from '@angular/core';
import { CanDeactivateFn } from '@angular/router';
import { SessionStore } from '../../core/auth/session.store';

export interface PendingChanges {
  hasPendingChanges(): boolean;
}

export const PENDING_CHANGES_MESSAGE =
  'Hay cambios sin guardar. ¿Quiere salir de todas formas? Se perderán los cambios.';

export const pendingChangesGuard: CanDeactivateFn<PendingChanges> = (component) =>
  !inject(SessionStore).isAuthenticated() ||
  !component?.hasPendingChanges() ||
  window.confirm(PENDING_CHANGES_MESSAGE);
