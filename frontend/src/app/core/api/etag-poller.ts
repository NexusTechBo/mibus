import { HttpContext, HttpResponse } from '@angular/common/http';
import { Observable, Subscription, timeout } from 'rxjs';
import { IF_NONE_MATCH, isNotModified } from './conditional-request';

export interface EtagPollerOptions<T> {
  intervalMs: number;
  request: (context: HttpContext) => Observable<HttpResponse<T>>;
  onValue: (value: T) => void;
  onNotModified?: () => void;
  onError?: (error: unknown) => void;
}

export class EtagPoller<T> {
  private etag: string | null = null;
  private timer: ReturnType<typeof setInterval> | undefined;
  private inFlight: Subscription | null = null;
  private running = false;
  private pauseWhenHidden = true;
  private readonly visibilityListener = () => this.onVisibilityChange();

  constructor(
    private readonly options: EtagPollerOptions<T>,
    private readonly document: Document = globalThis.document,
  ) {}

  get isRunning(): boolean {
    return this.running;
  }

  start(): void {
    if (this.running) {
      return;
    }
    this.running = true;
    this.document.addEventListener('visibilitychange', this.visibilityListener);
    this.resume();
  }

  stop(): void {
    this.running = false;
    this.document.removeEventListener('visibilitychange', this.visibilityListener);
    this.clearTimer();
    this.cancel();
    this.etag = null;
  }

  restart(): void {
    this.cancel();
    this.etag = null;
    if (!this.running) {
      this.start();
      return;
    }
    this.resume();
  }

  refresh(): void {
    if (this.running && !this.paused()) {
      this.poll();
    }
  }

  setPauseWhenHidden(pause: boolean): void {
    if (pause === this.pauseWhenHidden) {
      return;
    }
    this.pauseWhenHidden = pause;
    if (!this.running || !this.document.hidden) {
      return;
    }
    if (pause) {
      this.clearTimer();
    } else {
      this.resume();
    }
  }

  private paused(): boolean {
    return this.pauseWhenHidden && this.document.hidden;
  }

  private resume(): void {
    this.clearTimer();
    if (this.paused()) {
      return;
    }
    this.poll();
    this.timer = setInterval(() => {
      if (!this.inFlight || this.inFlight.closed) {
        this.poll();
      }
    }, this.options.intervalMs);
  }

  private poll(): void {
    this.cancel();
    const context = new HttpContext().set(IF_NONE_MATCH, this.etag);
    this.inFlight = this.options
      .request(context)
      .pipe(timeout(this.options.intervalMs))
      .subscribe({
        next: (response) => {
          this.inFlight = null;
          this.etag = response.headers.get('ETag');
          this.options.onValue(response.body as T);
        },
        error: (error: unknown) => {
          this.inFlight = null;
          if (isNotModified(error)) {
            this.options.onNotModified?.();
          } else {
            this.options.onError?.(error);
          }
        },
      });
  }

  private cancel(): void {
    this.inFlight?.unsubscribe();
    this.inFlight = null;
  }

  private clearTimer(): void {
    clearInterval(this.timer);
    this.timer = undefined;
  }

  private onVisibilityChange(): void {
    if (!this.running) {
      return;
    }
    if (this.paused()) {
      this.clearTimer();
    } else if (!this.document.hidden || this.timer === undefined) {
      this.resume();
    }
  }
}
