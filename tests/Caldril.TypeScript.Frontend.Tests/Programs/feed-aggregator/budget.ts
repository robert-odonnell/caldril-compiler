import type { Page } from "./types.ts";
import { BudgetError, RateLimitError, SourceError } from "./types.ts";

export interface Budget {
  readonly requests: number;
  // Simulated milliseconds a source may take in all, waits between retries included.
  readonly time: number;
}

// One source's simulated clock and request count. Every fetch has its own meter, so sources
// fetched side by side never share a clock.
export class Meter {
  readonly source: string;
  private readonly budget: Budget;
  private clock = 0;
  private sent = 0;
  private waits = 0;

  constructor(source: string, budget: Budget) {
    this.source = source;
    this.budget = budget;
  }

  get elapsed(): number {
    return this.clock;
  }

  get requests(): number {
    return this.sent;
  }

  get retries(): number {
    return this.waits;
  }

  // A request counts against the request budget and takes `latency` of simulated time.
  request(latency: number): void {
    if (this.sent >= this.budget.requests) {
      throw new BudgetError(this.source, "requests", this.budget.requests);
    }
    this.sent++;
    this.spend(latency);
  }

  wait(delay: number): void {
    this.waits++;
    this.spend(delay);
  }

  private spend(duration: number): void {
    if (this.clock + duration > this.budget.time) {
      // Abandoned at the deadline.
      this.clock = this.budget.time;
      throw new BudgetError(this.source, "time", this.budget.time);
    }
    this.clock += duration;
  }
}

export interface RetryPolicy {
  readonly attempts: number;
  // The pause before retry n is n times this, or what a rate limit asks for if that is longer.
  readonly backoff: number;
}

export interface Attempted<T> {
  readonly value: T;
  readonly attempts: number;
}

// Fetches a page or count until it succeeds, a failure is not retryable, or the
// attempts run out. Pauses advance the meter's clock, so they count against the time budget.
export async function retry<T extends Page | number>(
  meter: Meter,
  policy: RetryPolicy,
  operation: (attempt: number) => Promise<T>,
): Promise<Attempted<T>> {
  for (let attempt = 1; ; attempt++) {
    try {
      const value = await operation(attempt);
      return { value, attempts: attempt };
    } catch (error) {
      if (!(error instanceof SourceError) || !error.retryable || attempt >= policy.attempts) {
        throw error;
      }
      const pause = policy.backoff * attempt;
      meter.wait(error instanceof RateLimitError ? Math.max(pause, error.retryAfter) : pause);
    }
  }
}
