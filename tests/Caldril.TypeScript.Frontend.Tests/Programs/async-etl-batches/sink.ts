import { SinkOutageError } from "./records.ts";
import type { Located, Reject } from "./records.ts";
import type { Stage, StageOutput } from "./stages.ts";

export type WriteOutcome =
  | { readonly kind: "written" }
  | { readonly kind: "present"; readonly origin: number }
  | { readonly kind: "refused" };

// What the sink does wrong on one of its calls, counted from 1: it refuses the rows at
// the given positions of the batch, or all of them.
export interface FailureStep {
  readonly call: number;
  readonly refuses: readonly number[] | "all";
}

// A keyed table that never overwrites: a row whose key is already there is reported
// with the line of the row that holds the key. Calls fail as the script says.
export class ScriptedSink<T extends Located> {
  readonly name: string;
  private readonly keyOf: (row: T) => string;
  private readonly script = new Map<number, FailureStep>();
  private readonly table = new Map<string, T>();
  calls = 0;
  // Rows physically stored, over the sink's whole life.
  writes = 0;

  constructor(name: string, keyOf: (row: T) => string, script: readonly FailureStep[]) {
    this.name = name;
    this.keyOf = keyOf;
    for (const step of script) {
      this.script.set(step.call, step);
    }
  }

  rows(): T[] {
    return [...this.table.values()];
  }

  async write(batch: readonly T[]): Promise<WriteOutcome[]> {
    this.calls++;
    const step = this.script.get(this.calls);
    return batch.map((row, position): WriteOutcome => {
      if (step !== undefined && (step.refuses === "all" || step.refuses.includes(position))) {
        return { kind: "refused" };
      }
      const key = this.keyOf(row);
      const holder = this.table.get(key);
      if (holder !== undefined) {
        return { kind: "present", origin: holder.line };
      }
      this.table.set(key, row);
      this.writes++;
      return { kind: "written" };
    });
  }
}

export interface Receipt extends Located {
  // True when the row was already in the sink from an earlier, interrupted run.
  readonly replayed: boolean;
}

// Writes rows in batches. Rows the sink refuses are sent again, alone, up to the
// attempt limit; a key held by another line is a duplicate and is not loaded.
export class LoadStage<T extends Located> implements Stage<T, Receipt> {
  readonly name = "load";
  private readonly sink: ScriptedSink<T>;
  private readonly batchSize: number;
  private readonly maxAttempts: number;
  batches = 0;
  retries = 0;

  constructor(sink: ScriptedSink<T>, batchSize: number, maxAttempts: number) {
    this.sink = sink;
    this.batchSize = batchSize;
    this.maxAttempts = maxAttempts;
  }

  async run(items: readonly T[]): Promise<StageOutput<Receipt>> {
    const passed: Receipt[] = [];
    const rejected: Reject[] = [];
    for (let start = 0; start < items.length; start += this.batchSize) {
      this.batches++;
      let pending = items.slice(start, start + this.batchSize);
      for (let attempt = 1; pending.length > 0; attempt++) {
        if (attempt > this.maxAttempts) {
          throw new SinkOutageError(this.sink.name, this.batches, this.maxAttempts, pending.length);
        }
        this.retries += attempt > 1 ? 1 : 0;
        const outcomes = await this.sink.write(pending);
        const refused: T[] = [];
        pending.forEach((row, position) => {
          const outcome = outcomes[position];
          switch (outcome.kind) {
            case "written":
              passed.push({ line: row.line, replayed: false });
              break;
            case "present":
              if (outcome.origin === row.line) {
                passed.push({ line: row.line, replayed: true });
              } else {
                const reason = `its key was already loaded from line ${outcome.origin}`;
                rejected.push({ line: row.line, stage: this.name, cause: "duplicate", reason });
              }
              break;
            case "refused":
              refused.push(row);
              break;
            default: {
              const unreachable: never = outcome;
              return unreachable;
            }
          }
        });
        pending = refused;
      }
    }
    return { passed, rejected };
  }
}
