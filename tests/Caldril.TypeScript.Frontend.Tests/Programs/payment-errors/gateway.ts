import type { Card } from "./card.ts";
import { DeclinedError, GatewayError, GatewayTimeoutError, RateLimitedError } from "./errors.ts";

export class Clock {
  private ms = 0;

  get now(): number {
    return this.ms;
  }

  advance(ms: number): void {
    this.ms += ms;
  }
}

// What the gateway does to one call instead of answering it.
export type Fault =
  | { readonly kind: "timeout"; readonly afterMs: number }
  | { readonly kind: "rate-limit"; readonly retryAfterMs: number }
  | { readonly kind: "status"; readonly status: number }
  | { readonly kind: "crash"; readonly message: string };

export interface Authorization {
  readonly authCode: string;
  readonly amountCents: number;
  readonly at: number;
}

const LATENCY_MS = 80;

// A card processor with accounts, a block list, and scripted faults per payment reference.
export class ScriptedGateway {
  readonly name: string;
  opened = 0;
  closed = 0;
  settledCents = 0;
  private readonly clock: Clock;
  private readonly funds = new Map<string, number>();
  private readonly blocked = new Set<string>();
  private readonly scripts = new Map<string, Fault[]>();
  private authorizations = 0;

  constructor(name: string, clock: Clock) {
    this.name = name;
    this.clock = clock;
  }

  get charges(): number {
    return this.authorizations;
  }

  fund(cardNumber: string, cents: number): void {
    this.funds.set(cardNumber, cents);
  }

  block(cardNumber: string): void {
    this.blocked.add(cardNumber);
  }

  // The faults the next calls for `reference` meet, one per call; after them the gateway answers.
  script(reference: string, faults: readonly Fault[]): void {
    this.scripts.set(reference, [...faults]);
  }

  balance(cardNumber: string): number {
    return this.funds.get(cardNumber) ?? 0;
  }

  charge(card: Card, amountCents: number, reference: string): Authorization {
    this.opened++;
    try {
      const pending = this.scripts.get(reference);
      const fault = pending !== undefined && pending.length > 0 ? pending.shift() : undefined;
      if (fault !== undefined) throw this.failure(fault);
      this.clock.advance(LATENCY_MS);
      if (this.blocked.has(card.number)) throw new DeclinedError("lost_card", "the card was reported lost");
      const available = this.balance(card.number);
      if (available < amountCents) {
        throw new DeclinedError("insufficient_funds", `${amountCents - available} cents short`);
      }
      this.funds.set(card.number, available - amountCents);
      this.settledCents += amountCents;
      this.authorizations++;
      const authCode = `A-${String(this.authorizations).padStart(4, "0")}`;
      return { authCode, amountCents, at: this.clock.now };
    } finally {
      // The connection is given back whether the call answered, was declined or failed.
      this.closed++;
    }
  }

  private failure(fault: Fault): Error {
    switch (fault.kind) {
      case "timeout":
        this.clock.advance(fault.afterMs);
        return new GatewayTimeoutError(this.name, fault.afterMs);
      case "rate-limit":
        return new RateLimitedError(this.name, fault.retryAfterMs);
      case "status":
        this.clock.advance(LATENCY_MS);
        return new GatewayError(this.name, fault.status, "gateway_status", `${this.name} answered ${fault.status}`);
      case "crash":
        return new Error(fault.message);
      default: {
        const unreachable: never = fault;
        return unreachable;
      }
    }
  }
}
