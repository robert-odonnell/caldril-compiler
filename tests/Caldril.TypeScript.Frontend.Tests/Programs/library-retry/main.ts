import { Cancellation, CancelledError, constant, exponential, mapLimit, RateLimiter, retry, RetryError, timeout, TimeoutError, type Clock } from "./retry";

/** A clock whose time moves when everything waits. */
class TestClock implements Clock {
  private time = 0;
  private timers: { at: number; wake: () => void }[] = [];
  now = () => this.time;
  sleep(ms: number, signal?: Cancellation): Promise<void> {
    return new Promise((resolve) => {
      this.timers.push({ at: this.time + ms, wake: resolve });
      signal?.onCancel(resolve);
    });
  }
  async drain<T>(work: Promise<T>): Promise<T> {
    let settled = false;
    const done = work.finally(() => (settled = true));
    void done.catch(() => {});
    const finished = () => settled;
    while (!finished()) {
      for (let i = 0; i < 20; i++) await Promise.resolve();
      if (finished()) break;
      this.timers.sort((a, b) => a.at - b.at);
      const next = this.timers.shift();
      if (!next) throw new Error("Nothing left to wait for");
      this.time = Math.max(this.time, next.at);
      next.wake();
    }
    return done;
  }
}

const clock = new TestClock();
const flaky = (failures: number) => async (attempt: number) => {
  if (attempt <= failures) throw new Error(`no ${attempt}`);
  return `ok at ${clock.now()} on ${attempt}`;
};

console.log(await clock.drain(retry(flaky(2), { clock })));
console.log(await clock.drain(retry(flaky(3), {
  clock, attempts: 5, backoff: exponential(10, { max: 25 }),
  onRetry: (error, attempt, delay) => console.log("retry", attempt, delay, (error as Error).message),
})));

try {
  await clock.drain(retry(flaky(9), { clock, attempts: 2, backoff: constant(1) }));
} catch (error) {
  if (error instanceof RetryError) console.log(error.name, error.message, error.errors.map(String).join(", "));
}
await clock.drain(retry(flaky(9), { clock, shouldRetry: async (_, attempt) => attempt < 2 })).catch((error) => console.log("gave up:", (error as Error).message));

const signal = new Cancellation();
const cancelled = retry(flaky(9), { clock, attempts: 9, backoff: constant(1000), signal, onRetry: (_, n) => { if (n === 2) signal.cancel("enough"); } });
console.log(await clock.drain(cancelled).then(() => "?", (error) => error instanceof CancelledError && error.message));

const slow = clock.sleep(500).then(() => "slow");
const outcomes = await clock.drain(Promise.allSettled([timeout(slow, 100, clock), timeout(clock.sleep(5).then(() => "quick"), 100, clock)]));
for (const outcome of outcomes) {
  if (outcome.status === "fulfilled") console.log(outcome.value);
  else console.log(outcome.reason instanceof TimeoutError ? outcome.reason.ms : "other", String(outcome.reason));
}

const limiter = new RateLimiter(2, 100, clock);
const base = clock.now();
const starts = await clock.drain(Promise.all([1, 2, 3, 4, 5].map((n) => limiter.run(() => `${n}@${clock.now() - base}`))));
console.log(starts.join(" "));

let active = 0, most = 0;
const doubled = await clock.drain(mapLimit([5, 1, 4, 2, 3], 2, async (n, i) => {
  most = Math.max(most, ++active);
  await clock.sleep(n * 10);
  active--;
  return n * 2 + i;
}));
console.log(doubled.join(), most);
