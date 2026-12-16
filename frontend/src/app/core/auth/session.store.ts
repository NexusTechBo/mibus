import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { defer, finalize, firstValueFrom, Observable, shareReplay, Subject, timeout } from 'rxjs';
import { MeResponse } from '../../api/models/me-response';
import { AuthService } from '../../api/services/auth.service';
import { isProblem, readProblem } from '../../shared/forms/problem-details';
import { homePathFor, isTenantStaff } from './roles';
import { withoutSessionRefresh } from './session-context';
import { SESSION_TIMING, SessionMessage, TabCoordinator } from './tab-coordinator';

export const RENEW_BEFORE_EXPIRY_MS = 2 * 60 * 1000;
export const MIN_RENEW_DELAY_MS = 30 * 1000;
export const RENEW_JITTER_MS = 5 * 1000;
export const CONFLICT_PAUSE_MS = 400;
export const RETRY_DELAYS_MS = [5_000, 10_000, 20_000, 40_000, 60_000] as const;
export const REFRESH_CONFLICT = 'refresh-conflict';
export const REFRESH_TIMEOUT_MS = 15_000;
const MAX_TIMER_DELAY_MS = 2_147_483_647;

export type RenewOutcome = 'renewed' | 'conflict';
export type RenewalIssue = 'retrying' | 'failed';

export type SessionUser = Omit<MeResponse, 'sessionExpiresAt' | 'sessionExpiresInSeconds'>;

export class SessionUnavailableError extends Error {
  constructor(readonly reason: unknown) {
    super('No se pudo conectar con el servidor.');
  }
}

export function isServerUnavailable(error: unknown): boolean {
  const status = readProblem(error)?.status;
  return status !== undefined && (status === 0 || status === 429 || status >= 500);
}

function toUser(me: MeResponse): SessionUser {
  return { id: me.id, email: me.email, fullName: me.fullName, role: me.role, tenant: me.tenant };
}

function sameIdentity(user: SessionUser, me: MeResponse): boolean {
  return user.id === me.id && (user.tenant?.id ?? null) === (me.tenant?.id ?? null);
}

function sleep(ms: number): Promise<void> {
  return ms <= 0 ? Promise.resolve() : new Promise((resolve) => setTimeout(resolve, ms));
}

@Injectable({ providedIn: 'root' })
export class SessionStore {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly coordinator = inject(TabCoordinator);
  private readonly timing = inject(SESSION_TIMING);

  private readonly currentUser = signal<SessionUser | null>(null);
  private readonly expiresAt = signal<Date | null>(null);
  private readonly issue = signal<RenewalIssue | null>(null);
  private readonly clockOffset = signal(0);
  private readonly renewedEvents = new Subject<Date>();

  readonly user = this.currentUser.asReadonly();
  readonly sessionExpiresAt = this.expiresAt.asReadonly();
  readonly renewalIssue = this.issue.asReadonly();
  readonly serverClockOffsetMs = this.clockOffset.asReadonly();
  readonly isAuthenticated = computed(() => this.currentUser() !== null);
  readonly role = computed(() => this.currentUser()?.role ?? null);
  readonly tenant = computed(() => this.currentUser()?.tenant ?? null);
  readonly isTenantStaff = computed(() => isTenantStaff(this.role()));
  readonly renewed$: Observable<Date> = this.renewedEvents.asObservable();

  private loading: Promise<SessionUser | null> | null = null;
  private refreshInFlight: Observable<RenewOutcome> | null = null;
  private renewTimer: ReturnType<typeof setTimeout> | undefined;
  private deadline: number | null = null;
  private renewalGeneration = 0;
  private closing = false;

  constructor() {
    const subscription = this.coordinator.messages$.subscribe((message) =>
      this.onTabMessage(message),
    );
    inject(DestroyRef).onDestroy(() => {
      subscription.unsubscribe();
      this.cancelTimer();
      this.renewedEvents.complete();
    });
  }

  ensureLoaded(): Promise<SessionUser | null> {
    const user = this.currentUser();
    if (user) {
      return Promise.resolve(user);
    }
    this.loading ??= firstValueFrom(this.auth.getMe())
      .then((me) => {
        this.start(me);
        return this.currentUser();
      })
      .catch((error: unknown) => {
        if (isServerUnavailable(error)) {
          throw new SessionUnavailableError(error);
        }
        return null;
      })
      .finally(() => {
        this.loading = null;
      });
    return this.loading;
  }

  start(me: MeResponse): void {
    this.closing = false;
    this.currentUser.set(toUser(me));
    this.applyExpiry(me, false);
  }

  signIn(me: MeResponse): void {
    this.start(me);
    this.coordinator.post({ type: 'login', userId: me.id });
  }

  renew(): Observable<RenewOutcome> {
    if (!this.refreshInFlight) {
      const generation = this.renewalGeneration;
      this.refreshInFlight = defer(() =>
        this.coordinator.withRefreshLock(() => this.refreshUnderLock(generation)),
      ).pipe(
        finalize(() => {
          this.refreshInFlight = null;
        }),
        shareReplay({ bufferSize: 1, refCount: false }),
      );
    }
    return this.refreshInFlight;
  }

  retryRenewal(): void {
    this.cancelTimer();
    this.runScheduledRenewal(0);
  }

  async logout(): Promise<void> {
    this.closing = true;
    this.cancelTimer();
    await this.coordinator.withRefreshLock(() =>
      firstValueFrom(this.auth.logout(undefined, withoutSessionRefresh())).catch(() => undefined),
    );
    this.coordinator.post({ type: 'logout' });
    this.clear();
    this.closing = false;
    await this.router.navigateByUrl('/login');
  }

  async reloadProfile(): Promise<void> {
    if (!this.currentUser() || this.closing) {
      return;
    }
    try {
      this.acceptMe(await firstValueFrom(this.auth.getMe()));
    } catch {
      return;
    }
  }

  expire(): void {
    const wasAuthenticated = this.isAuthenticated();
    const returnUrl = this.router.url;
    this.clear();
    if (wasAuthenticated) {
      void this.router.navigate(['/login'], {
        queryParams: {
          motivo: 'expirada',
          returnUrl: returnUrl.startsWith('/login') ? null : returnUrl,
        },
      });
    }
  }

  clear(): void {
    this.cancelTimer();
    this.currentUser.set(null);
    this.expiresAt.set(null);
    this.issue.set(null);
    this.deadline = null;
  }

  private async refreshUnderLock(generation: number): Promise<RenewOutcome> {
    if (this.currentUser() && this.renewalGeneration !== generation) {
      return 'renewed';
    }
    try {
      const response = await firstValueFrom(
        this.auth
          .refreshSession(undefined, withoutSessionRefresh())
          .pipe(timeout(REFRESH_TIMEOUT_MS)),
      );
      const user = this.currentUser();
      if (user) {
        this.applyExpiry(response, true);
        this.coordinator.post({
          type: 'renewed',
          userId: user.id,
          sessionExpiresAt: response.sessionExpiresAt,
          sessionExpiresInSeconds: response.sessionExpiresInSeconds,
        });
      }
      return 'renewed';
    } catch (error) {
      if (isProblem(error, 409, REFRESH_CONFLICT)) {
        await sleep(CONFLICT_PAUSE_MS);
        void this.syncAfterConflict(0);
        return 'conflict';
      }
      if (isProblem(error, 401)) {
        this.expire();
      } else if (this.currentUser()) {
        this.issue.set('failed');
      }
      throw error;
    }
  }

  private async syncAfterConflict(attempt: number): Promise<void> {
    if (!this.currentUser() || this.closing) {
      return;
    }
    try {
      const me = await firstValueFrom(this.auth.getMe(undefined, withoutSessionRefresh()));
      this.acceptMe(me);
    } catch (error) {
      this.handleBackgroundFailure(error, attempt, () => void this.syncAfterConflict(attempt + 1));
    }
  }

  private acceptMe(me: MeResponse): void {
    const user = this.currentUser();
    if (!user || this.closing) {
      return;
    }
    if (!sameIdentity(user, me)) {
      this.switchIdentity(me);
      return;
    }
    this.currentUser.set(toUser(me));
    this.applyExpiry(me, true);
  }

  private switchIdentity(me: MeResponse): void {
    this.clear();
    this.start(me);
    void this.router.navigateByUrl(homePathFor(me.role));
  }

  private async reloadIdentity(attempt = 0): Promise<void> {
    this.cancelTimer();
    try {
      const me = await firstValueFrom(this.auth.getMe());
      const user = this.currentUser();
      if (user && sameIdentity(user, me)) {
        this.applyExpiry(me, true);
      } else {
        this.switchIdentity(me);
      }
    } catch (error) {
      if (isServerUnavailable(error)) {
        this.handleBackgroundFailure(error, attempt, () => void this.reloadIdentity(attempt + 1));
        return;
      }
      this.clear();
      void this.router.navigateByUrl('/login');
    }
  }

  private onTabMessage(message: SessionMessage): void {
    if (this.closing) {
      return;
    }
    const user = this.currentUser();
    switch (message.type) {
      case 'renewed':
        if (user && message.userId === user.id) {
          this.applyExpiry(message, true);
        } else if (user) {
          void this.reloadIdentity();
        }
        return;
      case 'login':
        if (!user) {
          void this.adoptExternalLogin();
        } else if (message.userId !== user.id) {
          void this.reloadIdentity();
        }
        return;
      case 'logout':
        if (user) {
          this.clear();
          void this.router.navigateByUrl('/login');
        }
        return;
    }
  }

  private async adoptExternalLogin(): Promise<void> {
    const user = await this.ensureLoaded().catch(() => null);
    if (user && this.router.url.startsWith('/login')) {
      await this.router.navigateByUrl(homePathFor(user.role));
    }
  }

  private applyExpiry(
    expiry: { sessionExpiresAt: string; sessionExpiresInSeconds: number },
    notify: boolean,
  ): void {
    if (!this.currentUser()) {
      return;
    }
    const absolute = new Date(expiry.sessionExpiresAt);
    this.expiresAt.set(Number.isNaN(absolute.getTime()) ? null : absolute);
    if (!Number.isNaN(absolute.getTime())) {
      const serverNow = absolute.getTime() - Math.max(0, expiry.sessionExpiresInSeconds) * 1000;
      this.clockOffset.set(serverNow - Date.now());
    }
    this.renewalGeneration += 1;
    this.issue.set(null);
    this.scheduleRenewal(Math.max(0, expiry.sessionExpiresInSeconds) * 1000);
    const shown = this.expiresAt();
    if (notify && shown) {
      this.renewedEvents.next(shown);
    }
  }

  private scheduleRenewal(expiresInMs: number): void {
    this.cancelTimer();
    this.deadline = this.timing.now() + expiresInMs;
    const jitter = Math.floor(this.timing.random() * RENEW_JITTER_MS);
    const delay = Math.min(
      MAX_TIMER_DELAY_MS,
      Math.max(MIN_RENEW_DELAY_MS, expiresInMs - RENEW_BEFORE_EXPIRY_MS) + jitter,
    );
    this.renewTimer = setTimeout(() => {
      this.renewTimer = undefined;
      this.runScheduledRenewal(0);
    }, delay);
  }

  private runScheduledRenewal(attempt: number): void {
    if (!this.currentUser() || this.closing) {
      return;
    }
    this.renew().subscribe({
      error: (error: unknown) =>
        this.handleBackgroundFailure(error, attempt, () => this.runScheduledRenewal(attempt + 1)),
    });
  }

  private handleBackgroundFailure(error: unknown, attempt: number, retry: () => void): void {
    if (!this.currentUser() || this.closing) {
      return;
    }
    if (isProblem(error, 401)) {
      this.expire();
      return;
    }
    const retryAfterMs = (readProblem(error)?.retryAfterSeconds ?? 0) * 1000;
    const wait = Math.max(
      retryAfterMs,
      RETRY_DELAYS_MS[Math.min(attempt, RETRY_DELAYS_MS.length - 1)],
    );
    if (this.deadline !== null && this.timing.now() + wait < this.deadline) {
      this.issue.set('retrying');
      this.cancelTimer();
      this.renewTimer = setTimeout(() => {
        this.renewTimer = undefined;
        retry();
      }, wait);
    } else {
      this.issue.set('failed');
    }
  }

  private cancelTimer(): void {
    if (this.renewTimer !== undefined) {
      clearTimeout(this.renewTimer);
      this.renewTimer = undefined;
    }
  }
}
