import { CircuitOpenError } from "./errors.ts";
import type { ServiceValue } from "./service.ts";
import type { Clock } from "./time.ts";

export type BreakerState = "closed" | "open" | "half-open";

export interface BreakerOptions {
  readonly failureThreshold: number; // failures in a row that open a closed circuit
  readonly coolDown: number; // ticks an open circuit rejects calls before it lets a trial through
  readonly trialCalls: number; // successes in a row that close a half-open circuit
  readonly trips: (error: { readonly message: string }) => boolean; // which failures count against the service
}

export interface Transition {
  readonly at: number;
  readonly from: BreakerState;
  readonly to: BreakerState;
  readonly reason: string;
}

// Guards calls that answer with a T. Closed, it passes calls through and counts failures; open,
// it rejects them at once; half-open, it lets trial calls decide between closing and reopening.
export class CircuitBreaker<T extends ServiceValue> {
  readonly name: string;
  private readonly clock: Clock;
  private readonly options: BreakerOptions;
  private readonly listener: ((transition: Transition) => void) | undefined;
  private readonly history: Transition[] = [];
  private current: BreakerState = "closed";
  private failures = 0;
  private successes = 0;
  private openedAt = 0;

  constructor(name: string, clock: Clock, options: BreakerOptions, listener?: (transition: Transition) => void) {
    this.name = name;
    this.clock = clock;
    this.options = options;
    this.listener = listener;
  }

  get state(): BreakerState {
    return this.current;
  }

  get transitions(): readonly Transition[] {
    return this.history;
  }

  async call(action: () => Promise<T>): Promise<T> {
    if (this.current === "open") {
      const retryAt = this.openedAt + this.options.coolDown;
      if (this.clock.now < retryAt) throw new CircuitOpenError(this.name, this.clock.now, retryAt);
      this.moveTo("half-open", "the cool-down is over");
    }
    try {
      const value = await action();
      this.succeeded();
      return value;
    } catch (error) {
      const failure = error instanceof Error ? error : new Error("the guarded call threw something that is no error");
      if (this.options.trips(failure)) this.failed();
      throw failure;
    }
  }

  private succeeded(): void {
    this.failures = 0;
    if (this.current !== "half-open") return;
    this.successes++;
    if (this.successes >= this.options.trialCalls) {
      this.moveTo("closed", `${this.successes} trial calls succeeded`);
    }
  }

  private failed(): void {
    if (this.current === "half-open") {
      this.moveTo("open", "a trial call failed");
      return;
    }
    this.failures++;
    if (this.failures >= this.options.failureThreshold) {
      this.moveTo("open", `${this.failures} failures in a row`);
    }
  }

  private moveTo(to: BreakerState, reason: string): void {
    const transition: Transition = { at: this.clock.now, from: this.current, to, reason };
    this.current = to;
    this.failures = 0;
    this.successes = 0;
    if (to === "open") this.openedAt = this.clock.now;
    this.history.push(transition);
    if (this.listener !== undefined) this.listener(transition);
  }
}
