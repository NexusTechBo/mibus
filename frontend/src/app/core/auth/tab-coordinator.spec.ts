import { TestBed } from '@angular/core/testing';
import {
  REFRESH_LOCK_NAME,
  SESSION_CHANNEL_NAME,
  SessionMessage,
  TabCoordinator,
} from './tab-coordinator';

class FakeBroadcastChannel {
  static readonly instances: FakeBroadcastChannel[] = [];
  readonly sent: unknown[] = [];
  onmessage: ((event: MessageEvent<unknown>) => void) | null = null;
  closed = false;

  constructor(readonly name: string) {
    FakeBroadcastChannel.instances.push(this);
  }

  postMessage(message: unknown): void {
    for (const other of FakeBroadcastChannel.instances) {
      if (other !== this && other.name === this.name && !other.closed) {
        other.onmessage?.(new MessageEvent('message', { data: message }));
      }
    }
    this.sent.push(message);
  }

  close(): void {
    this.closed = true;
  }
}

describe('TabCoordinator', () => {
  afterEach(() => {
    TestBed.resetTestingModule();
    FakeBroadcastChannel.instances.length = 0;
    vi.unstubAllGlobals();
  });

  it('envía y recibe mensajes de sesión por el canal compartido', () => {
    vi.stubGlobal('BroadcastChannel', FakeBroadcastChannel);
    const coordinator = TestBed.inject(TabCoordinator);
    const otherTab = new FakeBroadcastChannel(SESSION_CHANNEL_NAME);
    const received: SessionMessage[] = [];
    coordinator.messages$.subscribe((message) => received.push(message));

    coordinator.post({ type: 'logout' });
    expect(otherTab.sent).toEqual([]);
    expect(FakeBroadcastChannel.instances[0].name).toBe(SESSION_CHANNEL_NAME);
    expect(FakeBroadcastChannel.instances[0].sent).toEqual([{ type: 'logout' }]);

    otherTab.postMessage({ type: 'login', userId: 'u1' });
    otherTab.postMessage({ type: 'otra-cosa' });
    otherTab.postMessage(null);
    expect(received).toEqual([{ type: 'login', userId: 'u1' }]);

    TestBed.resetTestingModule();
    expect(FakeBroadcastChannel.instances[0].closed).toBe(true);
  });

  it('funciona sin BroadcastChannel', () => {
    vi.stubGlobal('BroadcastChannel', undefined);
    const coordinator = TestBed.inject(TabCoordinator);
    expect(() => coordinator.post({ type: 'logout' })).not.toThrow();
  });

  it('serializa el refresh entre pestañas con Web Locks', async () => {
    const queues = new Map<string, Promise<unknown>>();
    const request = vi.fn((name: string, task: () => Promise<unknown>) => {
      const run = (queues.get(name) ?? Promise.resolve()).then(() => task());
      queues.set(
        name,
        run.catch(() => undefined),
      );
      return run;
    });
    vi.stubGlobal('navigator', { ...navigator, locks: { request } });
    const coordinator = TestBed.inject(TabCoordinator);
    const order: string[] = [];
    let releaseFirst!: () => void;
    const firstHeld = new Promise<void>((resolve) => (releaseFirst = resolve));

    const first = coordinator.withRefreshLock(async () => {
      order.push('primera:inicio');
      await firstHeld;
      order.push('primera:fin');
      return 'primera';
    });
    const second = coordinator.withRefreshLock(async () => {
      order.push('segunda');
      return 'segunda';
    });
    await Promise.resolve();
    await Promise.resolve();
    expect(order).toEqual(['primera:inicio']);

    releaseFirst();
    expect(await Promise.all([first, second])).toEqual(['primera', 'segunda']);
    expect(order).toEqual(['primera:inicio', 'primera:fin', 'segunda']);
    expect(request).toHaveBeenCalledWith(REFRESH_LOCK_NAME, expect.any(Function));
  });

  it('sin Web Locks ejecuta la tarea directamente', async () => {
    vi.stubGlobal('navigator', { ...navigator, locks: undefined });
    const coordinator = TestBed.inject(TabCoordinator);
    expect(await coordinator.withRefreshLock(() => Promise.resolve(7))).toBe(7);
  });
});
