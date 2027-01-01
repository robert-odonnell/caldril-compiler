import { UpstreamError } from "./errors.ts";
import type { Clock, TickBudget } from "./time.ts";

export interface Stock {
  readonly sku: string;
  readonly units: number;
}

export type ServiceValue = number | Stock;

// What the service does with one call: it works for `ticks`, then answers or fails.
export type Step =
  | { readonly kind: "ok"; readonly ticks: number }
  | { readonly kind: "fail"; readonly ticks: number; readonly reason: string };

export function ok(ticks: number): Step {
  return { kind: "ok", ticks };
}

export function fail(ticks: number, reason: string): Step {
  return { kind: "fail", ticks, reason };
}

// A service that follows a script, one step per call that reaches it. After the script it is healthy.
export class ScriptedService<T> {
  readonly name: string;
  private readonly steps: readonly Step[];
  private readonly answer: (call: number) => T;
  private reached = 0;

  constructor(name: string, steps: readonly Step[], answer: (call: number) => T) {
    this.name = name;
    this.steps = steps;
    this.answer = answer;
  }

  get calls(): number {
    return this.reached;
  }

  async call(clock: Clock, budget: TickBudget): Promise<T> {
    const step = this.steps.at(this.reached) ?? ok(1);
    this.reached++;
    for (let i = 0; i < step.ticks; i++) {
      budget.spend();
      await Promise.resolve();
    }
    if (step.kind === "fail") throw new UpstreamError(this.name, clock.now, step.reason);
    return this.answer(this.reached);
  }
}
