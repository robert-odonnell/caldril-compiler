export interface Problem { readonly name: string; readonly message: string }

// The payment service's errors. Each carries a stable code, and `cause` holds the error it wraps.
export class PaymentError extends Error {
  readonly code: string;
  readonly wraps: Problem | undefined;

  constructor(code: string, message: string, cause?: Problem) {
    super(message);
    this.name = "PaymentError";
    this.code = code;
    this.wraps = cause;
  }
}

export interface FieldProblem {
  readonly field: string;
  readonly problem: string;
}

export class ValidationError extends PaymentError {
  readonly problems: readonly FieldProblem[];

  constructor(problems: readonly FieldProblem[]) {
    super("invalid_request", `${problems.length} invalid fields: ${problems.map((entry) => entry.field).join(", ")}`);
    this.name = "ValidationError";
    this.problems = problems;
  }
}

export class IdempotencyConflictError extends PaymentError {
  constructor(key: string) {
    super("idempotency_conflict", `key ${key} was first used with a different request`);
    this.name = "IdempotencyConflictError";
  }
}

export type DeclineReason = "insufficient_funds" | "lost_card" | "do_not_honor";

export class DeclinedError extends PaymentError {
  readonly reason: DeclineReason;

  constructor(reason: DeclineReason, detail: string) {
    super("card_declined", `declined (${reason}): ${detail}`);
    this.name = "DeclinedError";
    this.reason = reason;
  }
}

export class FraudHoldError extends PaymentError {
  readonly score: number;
  readonly rules: readonly string[];

  constructor(score: number, rules: readonly string[]) {
    super("fraud_hold", `held for review with score ${score}: ${rules.join(", ")}`);
    this.name = "FraudHoldError";
    this.score = score;
    this.rules = rules;
  }
}

// The gateway answered with an error status, or could not be reached at all (then `cause` says why).
export class GatewayError extends PaymentError {
  readonly gateway: string;
  readonly status: number;

  constructor(gateway: string, status: number, code: string, message: string, cause?: Problem) {
    super(code, message, cause);
    this.name = "GatewayError";
    this.gateway = gateway;
    this.status = status;
  }

  // Whether the same request may succeed if it is sent again.
  get transient(): boolean {
    return this.status >= 500;
  }
}

export class GatewayTimeoutError extends GatewayError {
  readonly afterMs: number;

  constructor(gateway: string, afterMs: number) {
    super(gateway, 504, "gateway_timeout", `${gateway} did not answer within ${afterMs} ms`);
    this.name = "GatewayTimeoutError";
    this.afterMs = afterMs;
  }
}

export class RateLimitedError extends GatewayError {
  readonly retryAfterMs: number;

  constructor(gateway: string, retryAfterMs: number) {
    super(gateway, 429, "rate_limited", `${gateway} asks to wait ${retryAfterMs} ms`);
    this.name = "RateLimitedError";
    this.retryAfterMs = retryAfterMs;
  }

  override get transient(): boolean {
    return true;
  }
}

export class RetriesExhaustedError extends PaymentError {
  readonly attempts: number;

  constructor(attempts: number, last: Problem) {
    super("retries_exhausted", `gave up after ${attempts} attempts`, last);
    this.name = "RetriesExhaustedError";
    this.attempts = attempts;
  }
}

export type Disposition = "retryable" | "user-fixable" | "fatal";

export function classify(error: Problem): Disposition {
  if (error instanceof GatewayError) return error.transient ? "retryable" : "fatal";
  if (error instanceof RetriesExhaustedError) return "retryable";
  if (error instanceof ValidationError || error instanceof IdempotencyConflictError) return "user-fixable";
  if (error instanceof DeclinedError) return error.reason === "insufficient_funds" ? "user-fixable" : "fatal";
  return "fatal"; // fraud holds, and anything that is not a payment error
}

// The result code reported to the caller, most specific class first.
export function resultCode(error: Problem): number {
  if (error instanceof ValidationError) return 422;
  if (error instanceof IdempotencyConflictError) return 409;
  if (error instanceof DeclinedError) return 402;
  if (error instanceof FraudHoldError) return 403;
  if (error instanceof RateLimitedError) return 429;
  if (error instanceof GatewayTimeoutError) return 504;
  if (error instanceof GatewayError) return 502;
  if (error instanceof RetriesExhaustedError) return 503;
  return 500;
}

// The error and everything it wraps, outermost first.
export function chain(error: Problem): Problem[] {
  const links: Problem[] = [];
  let current: Problem | undefined = error;
  while (current !== undefined) {
    links.push(current);
    current = current instanceof PaymentError ? current.wraps : undefined;
  }
  return links;
}
