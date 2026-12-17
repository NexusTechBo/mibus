import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { SessionStore } from '../../core/auth/session.store';
import { PENDING_CHANGES_MESSAGE, pendingChangesGuard } from './pending-changes.guard';

describe('pendingChangesGuard', () => {
  const authenticated = signal(true);

  beforeEach(() => {
    authenticated.set(true);
    TestBed.configureTestingModule({
      providers: [{ provide: SessionStore, useValue: { isAuthenticated: authenticated } }],
    });
  });

  const run = (pending: boolean) =>
    TestBed.runInInjectionContext(() =>
      pendingChangesGuard(
        { hasPendingChanges: () => pending },
        {} as ActivatedRouteSnapshot,
        {} as RouterStateSnapshot,
        {} as RouterStateSnapshot,
      ),
    );

  afterEach(() => vi.restoreAllMocks());

  it('deja salir sin preguntar si no hay cambios', () => {
    const confirm = vi.spyOn(window, 'confirm');
    expect(run(false)).toBe(true);
    expect(confirm).not.toHaveBeenCalled();
  });

  it('con cambios pendientes pregunta y respeta la respuesta', () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    expect(run(true)).toBe(false);
    expect(confirm).toHaveBeenCalledWith(PENDING_CHANGES_MESSAGE);
    confirm.mockReturnValue(true);
    expect(run(true)).toBe(true);
  });

  it('sin sesión (logout o sesión vencida) deja salir sin preguntar', () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    authenticated.set(false);
    expect(run(true)).toBe(true);
    expect(confirm).not.toHaveBeenCalled();
  });
});
