// What a guarded call can fail with. Each error names the service and the tick it happened at.
export class ServiceError extends Error {
  readonly service: string;
  readonly tick: number;

  constructor(service: string, tick: number, message: string) {
    super(`${service}: ${message}`);
    this.name = "ServiceError";
    this.service = service;
    this.tick = tick;
  }
}

// The breaker is open: the service was not called.
export class CircuitOpenError extends ServiceError {
  readonly retryAt: number;

  constructor(service: string, tick: number, retryAt: number) {
    super(service, tick, `circuit open until t=${retryAt}`);
    this.name = "CircuitOpenError";
    this.retryAt = retryAt;
  }
}

// The token bucket is empty: the service was not called.
export class RateLimitError extends ServiceError {
  readonly retryAt: number;

  constructor(service: string, tick: number, retryAt: number) {
    super(service, tick, `no token until t=${retryAt}`);
    this.name = "RateLimitError";
    this.retryAt = retryAt;
  }
}

// The call used up its tick budget before the service answered.
export class TimeoutError extends ServiceError {
  readonly budget: number;

  constructor(service: string, tick: number, budget: number) {
    super(service, tick, `no answer within ${budget} ticks`);
    this.name = "TimeoutError";
    this.budget = budget;
  }
}

// The service answered with a failure of its own.
export class UpstreamError extends ServiceError {
  readonly reason: string;

  constructor(service: string, tick: number, reason: string) {
    super(service, tick, `answered ${reason}`);
    this.name = "UpstreamError";
    this.reason = reason;
  }
}
