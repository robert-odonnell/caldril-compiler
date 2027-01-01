import { validate } from "./card.ts";
import type { PaymentRequest, YearMonth } from "./card.ts";
import { classify, FraudHoldError, GatewayError, IdempotencyConflictError, PaymentError } from "./errors.ts";
import { RateLimitedError, RetriesExhaustedError, ValidationError } from "./errors.ts";
import type { Authorization, Clock, ScriptedGateway } from "./gateway.ts";

export interface RetryPolicy {
  readonly maxAttempts: number;
  readonly baseDelayMs: number;
  readonly maxDelayMs: number;
}

interface Progress {
  attempts: number;
  waitedMs: number;
}

export type PaymentResult =
  | {
      readonly status: "captured";
      readonly authCode: string;
      readonly attempts: number;
      readonly waitedMs: number;
      readonly replayed: boolean;
    }
  | {
      readonly status: "failed";
      readonly error: { readonly name: string; readonly message: string; readonly code: string };
      readonly attempts: number;
      readonly waitedMs: number;
      readonly replayed: boolean;
    };

interface FraudRule {
  readonly name: string;
  readonly weight: number;
  readonly applies: (request: PaymentRequest, recentPayments: number) => boolean;
}

const HOLD_SCORE = 60;
const VELOCITY_WINDOW_MS = 60000;

function standardRules(): FraudRule[] {
  return [
    { name: "velocity", weight: 40, applies: (_request, recentPayments) => recentPayments >= 3 },
    { name: "large-amount", weight: 30, applies: (request) => request.amountCents >= 200000 },
    { name: "over-limit", weight: 100, applies: (request) => request.amountCents > 500000 },
  ];
}

// The delay before attempt n + 1: the base doubled n - 1 times, capped.
export function backoff(policy: RetryPolicy, attempt: number): number {
  let delay = policy.baseDelayMs;
  for (let i = 1; i < attempt && delay < policy.maxDelayMs; i++) {
    delay *= 2;
  }
  return Math.min(delay, policy.maxDelayMs);
}

export class PaymentService {
  started = 0;
  finished = 0;
  inFlight = 0;
  private readonly gateway: ScriptedGateway;
  private readonly clock: Clock;
  private readonly policy: RetryPolicy;
  private readonly today: YearMonth;
  private readonly rules = standardRules();
  private readonly results = new Map<string, { readonly fingerprint: string; readonly result: PaymentResult }>();
  private readonly accepted = new Map<string, number[]>();

  constructor(gateway: ScriptedGateway, clock: Clock, policy: RetryPolicy, today: YearMonth) {
    this.gateway = gateway;
    this.clock = clock;
    this.policy = policy;
    this.today = today;
  }

  // Never throws: a failure is a result. The counters balance whatever happens inside.
  pay(request: PaymentRequest): PaymentResult {
    this.started++;
    this.inFlight++;
    try {
      const fingerprint = `${request.customer}|${request.card.number}|${request.amountCents}|${request.currency}`;
      const earlier = this.results.get(request.idempotencyKey);
      if (earlier !== undefined) {
        if (earlier.fingerprint === fingerprint) return { ...earlier.result, replayed: true };
        const conflict = new IdempotencyConflictError(request.idempotencyKey);
        return { status: "failed", error: conflict, attempts: 0, waitedMs: 0, replayed: false };
      }
      const result = this.settle(request);
      // A request that failed validation was never accepted, so its key stays free for the fixed one.
      if (result.status === "captured" || !(result.error instanceof ValidationError)) {
        this.results.set(request.idempotencyKey, { fingerprint, result });
      }
      return result;
    } finally {
      this.inFlight--;
      this.finished++;
    }
  }

  private settle(request: PaymentRequest): PaymentResult {
    const progress: Progress = { attempts: 0, waitedMs: 0 };
    try {
      const problems = validate(request, this.today);
      if (problems.length > 0) throw new ValidationError(problems);
      this.screen(request);
      const authorization = this.chargeWithRetry(request, progress);
      return { status: "captured", authCode: authorization.authCode, ...progress, replayed: false };
    } catch (error) {
      const cause = error instanceof Error ? error : undefined;
      const failure = error instanceof PaymentError ? error : new PaymentError("internal_error", "unexpected failure", cause);
      return { status: "failed", error: failure, ...progress, replayed: false };
    }
  }

  // Adds up the weights of the rules that apply, and holds the payment at HOLD_SCORE.
  private screen(request: PaymentRequest): void {
    const since = this.clock.now - VELOCITY_WINDOW_MS;
    const times = this.accepted.get(request.customer) ?? [];
    const recent = times.filter((at) => at >= since).length;
    const hits = this.rules.filter((rule) => rule.applies(request, recent));
    const score = hits.reduce((sum, rule) => sum + rule.weight, 0);
    times.push(this.clock.now);
    this.accepted.set(request.customer, times);
    if (score >= HOLD_SCORE) throw new FraudHoldError(score, hits.map((rule) => rule.name));
  }

  private chargeWithRetry(request: PaymentRequest, progress: Progress): Authorization {
    while (true) {
      progress.attempts++;
      try {
        return this.gateway.charge(request.card, request.amountCents, request.idempotencyKey);
      } catch (error) {
        const failure = error instanceof PaymentError ? error : this.unreachable(error);
        if (classify(failure) !== "retryable") throw failure;
        if (progress.attempts >= this.policy.maxAttempts) throw new RetriesExhaustedError(progress.attempts, failure);
        const delay = backoff(this.policy, progress.attempts);
        const wait = failure instanceof RateLimitedError ? Math.max(delay, failure.retryAfterMs) : delay;
        this.clock.advance(wait);
        progress.waitedMs += wait;
      }
    }
  }

  // An error that is not ours came from the transport: the gateway could not be reached.
  private unreachable(error: unknown): PaymentError {
    const cause = error instanceof Error ? error : new Error("a non-error value was thrown");
    return new GatewayError(this.gateway.name, 502, "gateway_unreachable", `${this.gateway.name} could not be reached`, cause);
  }
}
