import { CircuitBreaker } from "./breaker.ts";
import type { BreakerOptions } from "./breaker.ts";
import { CircuitOpenError, RateLimitError, ServiceError, TimeoutError } from "./errors.ts";
import { ScriptedService } from "./service.ts";
import type { ServiceValue, Step } from "./service.ts";
import { Clock, TickBudget, TokenBucket } from "./time.ts";
export interface Unserved { readonly name: string; readonly message: string; readonly tick: number }

export interface Outcome<T> {
  readonly call: number;
  readonly at: number; // the tick the call was made at
  readonly value: T;
  readonly error: Unserved | undefined; // set when `value` is the fallback's
}

export interface Limits {
  readonly timeout: number; // the tick budget of one call
  readonly bucket: number; // the token bucket's capacity
  readonly refillEvery: number;
}

// A rate limiter failing a call says nothing about the service's health.
export function countsAgainstService(error: { readonly message: string }): boolean {
  return !(error instanceof RateLimitError);
}

// A service behind a breaker, a rate limiter and a timeout. A call that cannot be served is
// answered by the fallback, which is given the last good answer if there was one.
export class ServiceClient<T extends ServiceValue> {
  private readonly service: ScriptedService<T>;
  private readonly clock: Clock;
  private readonly breaker: CircuitBreaker<T>;
  private readonly bucket: TokenBucket;
  private readonly timeout: number;
  private readonly fallback: (lastGood: T | undefined, error: Unserved) => T;
  private lastGood: T | undefined = undefined;
  private made = 0;

  constructor(
    service: ScriptedService<T>,
    clock: Clock,
    breaker: CircuitBreaker<T>,
    limits: Limits,
    fallback: (lastGood: T | undefined, error: Unserved) => T,
  ) {
    this.service = service;
    this.clock = clock;
    this.breaker = breaker;
    this.bucket = new TokenBucket(service.name, clock, limits.bucket, limits.refillEvery);
    this.timeout = limits.timeout;
    this.fallback = fallback;
  }

  async request(): Promise<Outcome<T>> {
    this.made++;
    const at = this.clock.now;
    try {
      const value = await this.breaker.call(async () => {
        this.bucket.take();
        return await this.service.call(this.clock, new TickBudget(this.service.name, this.clock, this.timeout));
      });
      this.lastGood = value;
      return { call: this.made, at, value, error: undefined };
    } catch (error) {
      if (!(error instanceof ServiceError)) {
        throw error instanceof Error ? error : new Error("the service threw something that is no error");
      }
      return { call: this.made, at, value: this.fallback(this.lastGood, error), error };
    }
  }
}

export interface ClientPlan {
  readonly name: string;
  readonly steps: readonly Step[];
  readonly waits: readonly number[]; // idle ticks before each call
  readonly breaker: BreakerOptions;
  readonly limits: Limits;
}

export interface ClientSummary {
  readonly name: string;
  readonly calls: number;
  readonly served: number;
  readonly rejected: number; // circuit open
  readonly limited: number;
  readonly timedOut: number;
  readonly failed: number; // the service's own failures
  readonly reached: number; // calls that got as far as the service
  readonly path: string; // the breaker's states in order, each with the tick it began at
  readonly endedAt: number;
  readonly sum: number; // of every value returned, fallbacks included
}

// One client's whole run, on a clock, breaker, bucket and service of its own, so that several
// runs can be in flight together. The service answers with its call number times ten.
export async function runClient(plan: ClientPlan): Promise<ClientSummary> {
  const clock = new Clock();
  const service = new ScriptedService<number>(plan.name, plan.steps, (call) => call * 10);
  const breaker = new CircuitBreaker<number>(plan.name, clock, plan.breaker);
  const client = new ServiceClient<number>(service, clock, breaker, plan.limits, (lastGood) => lastGood ?? -1);
  let served = 0;
  let rejected = 0;
  let limited = 0;
  let timedOut = 0;
  let failed = 0;
  let sum = 0;
  for (const wait of plan.waits) {
    clock.advance(wait);
    const outcome = await client.request();
    sum += outcome.value;
    if (outcome.error === undefined) served++;
    else if (outcome.error instanceof CircuitOpenError) rejected++;
    else if (outcome.error instanceof RateLimitError) limited++;
    else if (outcome.error instanceof TimeoutError) timedOut++;
    else failed++;
  }
  const path = ["closed", ...breaker.transitions.map((transition) => `${transition.to}@${transition.at}`)].join(" > ");
  const calls = plan.waits.length;
  return { name: plan.name, calls, served, rejected, limited, timedOut, failed, reached: service.calls, path, endedAt: clock.now, sum };
}
