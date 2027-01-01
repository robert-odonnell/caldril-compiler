export interface Clock {
  now(): number;
  sleep(ms: number, signal?: Cancellation): Promise<void>;
}

export class CancelledError extends Error {
  override name = "CancelledError";
}

export class Cancellation {
  #reason: string | undefined;
  readonly #waiting: (() => void)[] = [];

  get cancelled(): boolean {
    return this.#reason !== undefined;
  }

  cancel(reason = "cancelled"): void {
    if (this.cancelled) return;
    this.#reason = reason;
    this.#waiting.splice(0).forEach((wake) => wake());
  }

  onCancel(wake: () => void): void {
    this.cancelled ? wake() : this.#waiting.push(wake);
  }

  check(): void {
    if (this.#reason !== undefined) throw new CancelledError(this.#reason);
  }
}

export type Backoff = (attempt: number) => number;
export const constant = (ms: number): Backoff => () => ms;
export const exponential = (base: number, { factor = 2, max = Infinity } = {}): Backoff => (attempt) =>
  Math.min(max, base * factor ** (attempt - 1));

export interface RetryOptions {
  attempts?: number;
  backoff?: Backoff;
  shouldRetry?: (error: unknown, attempt: number) => boolean | Promise<boolean>;
  onRetry?: (error: unknown, attempt: number, delay: number) => void;
  clock: Clock;
  signal?: Cancellation;
}

export class RetryError extends AggregateError {
  constructor(errors: unknown[], readonly attempts: number) {
    super(errors, `Failed after ${attempts} attempts`);
    this.name = "RetryError";
  }
}

export async function retry<T>(
  work: (attempt: number) => Promise<T> | T,
  { attempts = 3, backoff = exponential(100), shouldRetry = () => true, onRetry, clock, signal }: RetryOptions,
): Promise<T> {
  const errors: unknown[] = [];
  for (let attempt = 1; ; attempt++) {
    signal?.check();
    try {
      return await work(attempt);
    } catch (error) {
      errors.push(error);
      if (attempt >= attempts) throw new RetryError(errors, attempt);
      if (!(await shouldRetry(error, attempt))) throw error;
      const delay = backoff(attempt);
      onRetry?.(error, attempt, delay);
      await clock.sleep(delay, signal);
    }
  }
}

export class TimeoutError extends Error {
  constructor(readonly ms: number) {
    super(`Timed out after ${ms} ms`);
    this.name = "TimeoutError";
  }
}

export function timeout<T>(work: Promise<T>, ms: number, clock: Clock): Promise<T> {
  return Promise.race([work, clock.sleep(ms).then(() => Promise.reject(new TimeoutError(ms)))]);
}

/** At most `limit` starts in each `interval`; the others wait for their turn. */
export class RateLimiter {
  private readonly starts: number[] = [];
  private tail: Promise<unknown> = Promise.resolve();

  constructor(private readonly limit: number, private readonly interval: number, private readonly clock: Clock) {}

  run<T>(work: () => Promise<T> | T): Promise<T> {
    const turn = this.tail.then(() => this.wait());
    this.tail = turn;
    return turn.then(work);
  }

  private async wait(): Promise<void> {
    const now = this.clock.now();
    while (this.starts.length > 0 && this.starts[0] <= now - this.interval) this.starts.shift();
    if (this.starts.length >= this.limit) {
      await this.clock.sleep(this.starts[0] + this.interval - now);
      return this.wait();
    }
    this.starts.push(this.clock.now());
  }
}

/** Runs at most `size` tasks at a time and keeps their order in the result. */
export async function mapLimit<T, R>(items: Iterable<T>, size: number, work: (item: T, index: number) => Promise<R>): Promise<R[]> {
  const all = [...items];
  const queue = all.entries();
  const results = new Map<number, R>();
  const worker = async () => {
    for (const [index, item] of queue) results.set(index, await work(item, index));
  };
  await Promise.all(Array.from({ length: size }, worker));
  return all.map((_, index) => results.get(index)!);
}
