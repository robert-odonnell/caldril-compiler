import { RetriesExhausted, RetryableError } from "./errors.ts";
import type { Clock } from "./services.ts";
export interface Problem { readonly name: string; readonly message: string }

/** One step of a saga. Both actions return a short note for the audit log. */
export interface SagaStep<C> {
  readonly name: string;
  execute(context: C): Promise<string>;
  /** Undoes a completed `execute`. A step that cannot be undone leaves it out. */
  compensate?(context: C): Promise<string>;
}

export interface RetryPolicy {
  readonly maxAttempts: number;
  /** The wait before the second attempt, in ms; it doubles for each attempt after that. */
  readonly baseDelay: number;
}

/** What happened in one saga, in order, each line stamped with the simulated time. */
export class AuditLog {
  private readonly clock: Clock;
  private readonly entries: string[] = [];

  constructor(clock: Clock) {
    this.clock = clock;
  }

  record(step: string, text: string): void {
    this.entries.push(`t=${String(this.clock.now()).padStart(4)} ${step.padEnd(15)}${text}`);
  }

  lines(): readonly string[] {
    return this.entries;
  }
}

/** `stranded` lists the completed steps whose compensation failed: they need someone's attention. */
export type Outcome =
  | { readonly status: "completed"; readonly steps: number }
  | { readonly status: "compensated"; readonly failed: string; readonly cause: Problem; readonly undone: readonly string[] }
  | { readonly status: "stuck"; readonly failed: string; readonly cause: Problem; readonly undone: readonly string[]; readonly stranded: readonly string[] };

function describe(error: unknown): Problem {
  return error instanceof Error ? error : new Error("a step threw something that is not an Error");
}

export class Saga<C> {
  private readonly steps: readonly SagaStep<C>[];
  private readonly clock: Clock;
  private readonly log: AuditLog;
  private readonly policy: RetryPolicy;

  constructor(steps: readonly SagaStep<C>[], clock: Clock, log: AuditLog, policy: RetryPolicy) {
    this.steps = steps;
    this.clock = clock;
    this.log = log;
    this.policy = policy;
  }

  /** Runs the steps in order. When one fails, the completed ones are compensated, newest first. */
  async run(context: C): Promise<Outcome> {
    const started = this.clock.now();
    const completed: SagaStep<C>[] = [];
    try {
      for (const step of this.steps) {
        try {
          await this.withRetries(step.name, "", () => step.execute(context));
          completed.push(step);
        } catch (error) {
          return await this.rollBack(step.name, describe(error), completed, context);
        }
      }
      return { status: "completed", steps: completed.length };
    } finally {
      this.log.record("saga", `closed after ${this.clock.now() - started} ms`);
    }
  }

  private async rollBack(failed: string, cause: Problem, completed: readonly SagaStep<C>[], context: C): Promise<Outcome> {
    const undone: string[] = [];
    const stranded: string[] = [];
    for (const step of [...completed].reverse()) {
      if (step.compensate === undefined) {
        this.log.record(step.name, "cannot be undone, left as it is");
        continue;
      }
      try {
        await this.withRetries(step.name, "undo ", () => step.compensate?.(context) ?? Promise.resolve("nothing to undo"));
        undone.push(step.name);
      } catch (error) {
        // A failed compensation does not stop the others: undo as much as possible.
        stranded.push(`${step.name} (${describe(error).name})`);
      }
    }
    return stranded.length === 0 ? { status: "compensated", failed, cause, undone } : { status: "stuck", failed, cause, undone, stranded };
  }

  /** Calls the action, again after a growing delay while it fails with a retryable error. */
  private async withRetries(step: string, prefix: string, action: () => Promise<string>): Promise<void> {
    let delay = this.policy.baseDelay;
    for (let attempt = 1; ; attempt++) {
      try {
        const note = await action();
        this.log.record(step, `${prefix}ok${attempt > 1 ? ` on attempt ${attempt}` : ""}: ${note}`);
        return;
      } catch (error) {
        const problem = describe(error);
        if (!(problem instanceof RetryableError)) {
          this.log.record(step, `${prefix}FAILED: ${problem.name}: ${problem.message}`);
          throw error;
        }
        if (attempt >= this.policy.maxAttempts) {
          const exhausted = new RetriesExhausted(attempt, problem);
          this.log.record(step, `${prefix}FAILED: ${exhausted.name}: ${exhausted.message}`);
          throw exhausted;
        }
        const wait = Math.max(delay, problem.retryAfter);
        this.log.record(step, `${prefix}attempt ${attempt}: ${problem.message}; waiting ${wait} ms`);
        await this.clock.sleep(wait);
        delay *= 2;
      }
    }
  }
}
