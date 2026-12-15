export interface Throttled<T> {
  (value: T): void;
  flush(): void;
  cancel(): void;
}

export function throttle<T>(apply: (value: T) => void, intervalMs: number): Throttled<T> {
  let lastRun = -Infinity;
  let pending: { value: T } | null = null;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const run = (value: T) => {
    lastRun = Date.now();
    pending = null;
    apply(value);
  };

  const fire = () => {
    timer = undefined;
    if (pending) {
      run(pending.value);
    }
  };

  const throttled = ((value: T) => {
    const wait = lastRun + intervalMs - Date.now();
    if (wait <= 0 && timer === undefined) {
      run(value);
      return;
    }
    pending = { value };
    timer ??= setTimeout(fire, Math.max(0, wait));
  }) as Throttled<T>;

  throttled.flush = () => {
    clearTimeout(timer);
    fire();
  };
  throttled.cancel = () => {
    clearTimeout(timer);
    timer = undefined;
    pending = null;
  };
  return throttled;
}
