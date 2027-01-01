import { RateLimitError, TimeoutError } from "./errors.ts";

// Simulated time. Every client has a clock of its own.
export class Clock {
  private ticks = 0;

  get now(): number {
    return this.ticks;
  }

  advance(ticks: number): void {
    this.ticks += ticks;
  }
}

// A timeout as a budget of ticks: the callee spends one tick at a time and is cut off when none is left.
export class TickBudget {
  private readonly service: string;
  private readonly clock: Clock;
  private readonly limit: number;
  private used = 0;

  constructor(service: string, clock: Clock, limit: number) {
    this.service = service;
    this.clock = clock;
    this.limit = limit;
  }

  spend(): void {
    if (this.used === this.limit) throw new TimeoutError(this.service, this.clock.now, this.limit);
    this.used++;
    this.clock.advance(1);
  }
}

// A token bucket: a call takes one token, and one token comes back every `refillEvery` ticks.
export class TokenBucket {
  private readonly service: string;
  private readonly clock: Clock;
  private readonly capacity: number;
  private readonly refillEvery: number;
  private tokens: number;
  private refilledAt: number;

  constructor(service: string, clock: Clock, capacity: number, refillEvery: number) {
    this.service = service;
    this.clock = clock;
    this.capacity = capacity;
    this.refillEvery = refillEvery;
    this.tokens = capacity;
    this.refilledAt = clock.now;
  }

  take(): void {
    this.refill();
    if (this.tokens === 0) {
      throw new RateLimitError(this.service, this.clock.now, this.refilledAt + this.refillEvery);
    }
    this.tokens--;
  }

  private refill(): void {
    if (this.tokens === this.capacity) {
      // A full bucket earns nothing: the next interval starts when a token is taken.
      this.refilledAt = this.clock.now;
      return;
    }
    const earned = Math.floor((this.clock.now - this.refilledAt) / this.refillEvery);
    if (earned === 0) return;
    this.tokens = Math.min(this.capacity, this.tokens + earned);
    this.refilledAt = this.tokens === this.capacity ? this.clock.now : this.refilledAt + earned * this.refillEvery;
  }
}
