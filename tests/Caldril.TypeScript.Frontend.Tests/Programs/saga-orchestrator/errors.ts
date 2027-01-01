export interface Unserved { readonly name: string; readonly message: string; readonly service: string }

/** A failure reported by one of the simulated services. */
export abstract class ServiceError extends Error {
  readonly service: string;

  constructor(service: string, message: string) {
    super(message);
    this.name = "ServiceError";
    this.service = service;
  }
}

/** The same call may succeed if it is made again. */
export class RetryableError extends ServiceError {
  /** How long the service asks the caller to wait, in ms; zero when it does not say. */
  readonly retryAfter: number;

  constructor(service: string, message: string, retryAfter: number) {
    super(service, message);
    this.name = "RetryableError";
    this.retryAfter = retryAfter;
  }
}

/** Trying again cannot help: the request itself is refused, or the service is gone. */
export class FatalError extends ServiceError {
  constructor(service: string, message: string) {
    super(service, message);
    this.name = "FatalError";
  }
}

export class ServiceTimeout extends RetryableError {
  constructor(service: string, operation: string, after: number) {
    super(service, `${service}.${operation} timed out after ${after} ms`, 0);
    this.name = "ServiceTimeout";
  }
}

export class ServiceBusy extends RetryableError {
  constructor(service: string, operation: string, retryAfter: number) {
    super(service, `${service}.${operation} is busy, retry after ${retryAfter} ms`, retryAfter);
    this.name = "ServiceBusy";
  }
}

export class OutOfStock extends FatalError {
  readonly missing: number;

  constructor(sku: string, requested: number, available: number) {
    super("inventory", `${requested} x ${sku} requested, ${available} available`);
    this.name = "OutOfStock";
    this.missing = requested - available;
  }
}

export class PaymentDeclined extends FatalError {
  readonly shortBy: number;

  constructor(customer: string, shortBy: number) {
    super("payments", `${customer} is ${shortBy} cents short`);
    this.name = "PaymentDeclined";
    this.shortBy = shortBy;
  }
}

export class AddressRejected extends FatalError {
  constructor(region: string) {
    super("shipping", `no delivery to ${region}`);
    this.name = "AddressRejected";
  }
}

/** A retryable failure that was still failing when the attempts ran out. */
export class RetriesExhausted extends Error {
  readonly attempts: number;
  readonly last: Unserved;

  constructor(attempts: number, last: Unserved) {
    super(`gave up after ${attempts} attempts: ${last.message}`);
    this.name = "RetriesExhausted";
    this.attempts = attempts;
    this.last = last;
  }
}
