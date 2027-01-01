import { CircuitOpen, RateLimitError, RetriesExhausted, ServiceError } from "./errors.ts";

// Time is simulated: waiting advances this clock, and nothing sleeps.
export class Clock {
  private time = 0;

  now(): number {
    return this.time;
  }

  advance(milliseconds: number): void {
    this.time += milliseconds;
  }
}

export type Backoff =
  | { readonly kind: "fixed"; readonly delay: number }
  | { readonly kind: "linear"; readonly step: number }
  | { readonly kind: "exponential"; readonly base: number; readonly factor: number; readonly cap: number };

export interface RetryPolicy {
  readonly maxAttempts: number;
  readonly backoff: Backoff;
  // The total time the retries may take, or 0 for no limit.
  readonly budget: number;
}

export function delayBefore(backoff: Backoff, retry: number): number {
  switch (backoff.kind) {
    case "fixed":
      return backoff.delay;
    case "linear":
      return backoff.step * retry;
    case "exponential": {
      let delay = backoff.base;
      for (let i = 1; i < retry; i++) {
        delay *= backoff.factor;
        if (delay >= backoff.cap) {
          return backoff.cap;
        }
      }
      return Math.min(delay, backoff.cap);
    }
  }
}

export interface Attempt {
  readonly number: number;
  readonly at: number;
  readonly error: string | null;
}

export interface RetryResult<T> {
  readonly value: T;
  readonly attempts: readonly Attempt[];
  readonly waited: number;
}

export async function retry<T extends string>(
  clock: Clock,
  policy: RetryPolicy,
  operation: (attempt: number) => Promise<T>,
  log?: Attempt[],
): Promise<RetryResult<T>> {
  const attempts: Attempt[] = log ?? [];
  const started = clock.now();
  let waited = 0;
  for (let attempt = 1; ; attempt++) {
    try {
      const value = await operation(attempt);
      attempts.push({ number: attempt, at: clock.now(), error: null });
      return { value, attempts, waited };
    } catch (error) {
      if (!(error instanceof Error)) {
        throw error;
      }
      attempts.push({ number: attempt, at: clock.now(), error: error.name + ": " + error.message });
      const retryable = error instanceof ServiceError && error.retryable;
      if (!retryable) {
        throw error;
      }
      if (attempt >= policy.maxAttempts) {
        throw new RetriesExhausted(attempt, error);
      }
      let delay = delayBefore(policy.backoff, attempt);
      if (error instanceof RateLimitError && error.retryAfter > delay) {
        delay = error.retryAfter;
      }
      if (policy.budget > 0 && clock.now() - started + delay > policy.budget) {
        throw new RetriesExhausted(attempt, error);
      }
      clock.advance(delay);
      waited += delay;
    }
  }
}

type BreakerState = "closed" | "open" | "half-open";

// Opens after `threshold` consecutive failures and lets one trial call through
// once `cooldown` has passed.
export class CircuitBreaker {
  private state: BreakerState = "closed";
  private failures = 0;
  private openedAt = 0;
  private readonly name: string;
  private readonly threshold: number;
  private readonly cooldown: number;
  private readonly clock: Clock;
  readonly transitions: string[] = [];

  constructor(name: string, clock: Clock, threshold: number, cooldown: number) {
    this.name = name;
    this.clock = clock;
    this.threshold = threshold;
    this.cooldown = cooldown;
  }

  private move(to: BreakerState): void {
    this.transitions.push(this.state + "->" + to + "@" + String(this.clock.now()));
    this.state = to;
  }

  async call<T extends string>(operation: () => Promise<T>): Promise<T> {
    if (this.state === "open") {
      if (this.clock.now() - this.openedAt < this.cooldown) {
        throw new CircuitOpen(this.name, this.openedAt + this.cooldown);
      }
      this.move("half-open");
    }
    try {
      const value = await operation();
      if (this.state !== "closed") {
        this.move("closed");
      }
      this.failures = 0;
      return value;
    } catch (error) {
      this.failures++;
      if (this.state === "half-open" || this.failures >= this.threshold) {
        this.openedAt = this.clock.now();
        if (this.state !== "open") {
          this.move("open");
        }
      }
      throw error;
    }
  }
}
