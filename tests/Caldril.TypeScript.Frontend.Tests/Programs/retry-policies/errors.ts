export class ServiceError extends Error {
  readonly service: string;

  constructor(service: string, message: string) {
    super(message);
    this.name = "ServiceError";
    this.service = service;
  }

  get retryable(): boolean {
    return false;
  }
}

export class TransientError extends ServiceError {
  constructor(service: string, message: string) {
    super(service, message);
    this.name = "TransientError";
  }

  override get retryable(): boolean {
    return true;
  }
}

export class RateLimitError extends TransientError {
  readonly retryAfter: number;

  constructor(service: string, retryAfter: number) {
    super(service, "rate limited, retry after " + String(retryAfter) + " ms");
    this.name = "RateLimitError";
    this.retryAfter = retryAfter;
  }
}

export class TimeoutError extends TransientError {
  readonly after: number;

  constructor(service: string, after: number) {
    super(service, "timed out after " + String(after) + " ms");
    this.name = "TimeoutError";
    this.after = after;
  }
}

export class ValidationError extends ServiceError {
  readonly field: string;

  constructor(service: string, field: string, message: string) {
    super(service, field + ": " + message);
    this.name = "ValidationError";
    this.field = field;
  }
}

export class NotFoundError extends ServiceError {
  constructor(service: string, what: string) {
    super(service, what + " was not found");
    this.name = "NotFoundError";
  }
}

export class RetriesExhausted extends Error {
  readonly attempts: number;
  readonly last: { readonly message: string };

  constructor(attempts: number, last: { readonly message: string }) {
    super("gave up after " + String(attempts) + " attempts: " + last.message);
    this.name = "RetriesExhausted";
    this.attempts = attempts;
    this.last = last;
  }
}

export class CircuitOpen extends Error {
  readonly until: number;

  constructor(name: string, until: number) {
    super("circuit " + name + " is open until t=" + String(until));
    this.name = "CircuitOpen";
    this.until = until;
  }
}
