export interface Clock {
  now(): number;
  sleep(ms: number): Promise<void>;
}

/** Time that passes at once: sleepers wake in the order of their times. */
export class VirtualClock implements Clock {
  private time = 0;
  private readonly sleepers: { at: number; wake: () => void }[] = [];

  now = () => this.time;

  sleep(ms: number): Promise<void> {
    const { promise, resolve } = Promise.withResolvers<void>();
    const at = this.time + ms;
    const index = this.sleepers.findIndex(s => s.at > at);
    this.sleepers.splice(index < 0 ? this.sleepers.length : index, 0, { at, wake: resolve });
    return promise;
  }

  async run<T>(work: Promise<T>): Promise<T> {
    let finished = false;
    void work.finally(() => (finished = true)).catch(() => {});
    while (!finished) {
      for (let i = 0; i < 20; i++) await null;
      const next = finished ? undefined : this.sleepers.shift();
      if (next) {
        this.time = next.at;
        next.wake();
      }
    }
    return work;
  }
}
