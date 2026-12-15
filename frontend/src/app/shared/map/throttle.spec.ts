import { throttle } from './throttle';

describe('throttle', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-12-15T12:00:00Z'));
  });

  afterEach(() => vi.useRealTimers());

  it('aplica el primer valor de inmediato y el último del intervalo al terminarlo', () => {
    const apply = vi.fn();
    const update = throttle(apply, 1000);

    update(1);
    update(2);
    update(3);

    expect(apply.mock.calls).toEqual([[1]]);
    vi.advanceTimersByTime(999);
    expect(apply).toHaveBeenCalledTimes(1);
    vi.advanceTimersByTime(1);
    expect(apply.mock.calls).toEqual([[1], [3]]);
  });

  it('no aplica más de una vez por segundo con actualizaciones continuas', () => {
    const apply = vi.fn();
    const update = throttle(apply, 1000);

    for (let i = 0; i < 100; i++) {
      update(i);
      vi.advanceTimersByTime(50);
    }
    vi.advanceTimersByTime(1000);

    expect(apply.mock.calls.length).toBeLessThanOrEqual(6);
    expect(apply).toHaveBeenLastCalledWith(99);
  });

  it('vuelve a aplicar de inmediato cuando pasó el intervalo', () => {
    const apply = vi.fn();
    const update = throttle(apply, 1000);

    update('a');
    vi.advanceTimersByTime(1500);
    update('b');

    expect(apply.mock.calls).toEqual([['a'], ['b']]);
  });

  it('flush aplica lo pendiente y cancel lo descarta', () => {
    const apply = vi.fn();
    const update = throttle(apply, 1000);

    update(1);
    update(2);
    update.flush();
    expect(apply.mock.calls).toEqual([[1], [2]]);

    vi.advanceTimersByTime(1000);
    update(3);
    update(4);
    update.cancel();
    vi.advanceTimersByTime(2000);
    expect(apply.mock.calls).toEqual([[1], [2], [3]]);
  });
});
