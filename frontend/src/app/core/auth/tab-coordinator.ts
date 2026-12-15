import { DestroyRef, inject, Injectable, InjectionToken } from '@angular/core';
import { Observable, Subject } from 'rxjs';

export const SESSION_CHANNEL_NAME = 'mibus-session';
export const REFRESH_LOCK_NAME = 'mibus-refresh';

export type SessionMessage =
  | { type: 'renewed'; userId: string; sessionExpiresAt: string; sessionExpiresInSeconds: number }
  | { type: 'login'; userId: string }
  | { type: 'logout' };

export interface SessionTiming {
  now(): number;
  random(): number;
}

export const SESSION_TIMING = new InjectionToken<SessionTiming>('SESSION_TIMING', {
  providedIn: 'root',
  factory: () => ({ now: () => performance.now(), random: () => Math.random() }),
});

function isSessionMessage(value: unknown): value is SessionMessage {
  const type = (value as { type?: unknown } | null)?.type;
  return type === 'renewed' || type === 'login' || type === 'logout';
}

@Injectable({ providedIn: 'root' })
export class TabCoordinator {
  private readonly incoming = new Subject<SessionMessage>();
  private readonly channel: BroadcastChannel | null =
    typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel(SESSION_CHANNEL_NAME);

  readonly messages$: Observable<SessionMessage> = this.incoming.asObservable();

  constructor() {
    if (this.channel) {
      this.channel.onmessage = (event: MessageEvent<unknown>) => {
        if (isSessionMessage(event.data)) {
          this.incoming.next(event.data);
        }
      };
    }
    inject(DestroyRef).onDestroy(() => {
      this.channel?.close();
      this.incoming.complete();
    });
  }

  post(message: SessionMessage): void {
    try {
      this.channel?.postMessage(message);
    } catch {
      return;
    }
  }

  withRefreshLock<T>(task: () => Promise<T>): Promise<T> {
    const locks = typeof navigator === 'undefined' ? undefined : navigator.locks;
    return locks?.request ? locks.request(REFRESH_LOCK_NAME, () => task()) : task();
  }
}
