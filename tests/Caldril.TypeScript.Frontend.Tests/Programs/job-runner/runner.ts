import type { Thumbnail } from "./jobs.ts";

export interface Job<T> {
  readonly name: string;
  // The simulated cost of the job, in ticks; there are no real timers here.
  readonly cost: number;
  run(): Promise<T>;
}

export type Outcome<T> =
  | { readonly status: "done"; readonly name: string; readonly value: T; readonly cost: number }
  | { readonly status: "failed"; readonly name: string; readonly error: string; readonly cost: number }
  | { readonly status: "skipped"; readonly name: string; readonly reason: string };

export class JobError extends Error {
  readonly job: string;

  constructor(job: string, message: string) {
    super(message);
    this.name = "JobError";
    this.job = job;
  }
}

export interface RunReport<T> {
  readonly outcomes: readonly Outcome<T>[];
  readonly batches: number;
  // Ticks if the jobs ran one after another, and with the batches run in parallel.
  readonly sequentialTicks: number;
  readonly parallelTicks: number;
}

async function settle<T extends number | Thumbnail>(job: Job<T>): Promise<Outcome<T>> {
  try {
    const value = await job.run();
    return { status: "done", name: job.name, value, cost: job.cost };
  } catch (error) {
    const message = error instanceof Error ? error.message : "unknown failure";
    return { status: "failed", name: job.name, error: message, cost: job.cost };
  }
}

export interface RunOptions {
  readonly concurrency: number;
  readonly stopOnFailure: boolean;
}

// Runs the jobs in batches of `concurrency`. The outcomes come back in the order
// the jobs were given, whatever order they finish in.
export async function runAll<T extends number | Thumbnail>(jobs: readonly Job<T>[], options: RunOptions): Promise<RunReport<T>> {
  if (!Number.isInteger(options.concurrency) || options.concurrency < 1) {
    throw new RangeError("concurrency must be at least 1");
  }
  const outcomes: Outcome<T>[] = [];
  let batches = 0;
  let sequentialTicks = 0;
  let parallelTicks = 0;
  let stopped = false;
  for (let start = 0; start < jobs.length; start += options.concurrency) {
    const batch = jobs.slice(start, start + options.concurrency);
    if (stopped) {
      for (const job of batch) {
        outcomes.push({ status: "skipped", name: job.name, reason: "an earlier batch failed" });
      }
      continue;
    }
    batches++;
    const settled = await Promise.all(batch.map((job) => settle(job)));
    let longest = 0;
    for (const outcome of settled) {
      outcomes.push(outcome);
      if (outcome.status !== "skipped") {
        sequentialTicks += outcome.cost;
        longest = Math.max(longest, outcome.cost);
      }
      if (outcome.status === "failed" && options.stopOnFailure) {
        stopped = true;
      }
    }
    parallelTicks += longest;
  }
  return { outcomes, batches, sequentialTicks, parallelTicks };
}

// Maps every item through an async function, a limited number at a time, keeping
// the input order.
export async function mapLimit<A, B>(
  items: readonly A[],
  limit: number,
  transform: (item: A, index: number) => Promise<B>,
): Promise<B[]> {
  const results: B[] = [];
  for (let start = 0; start < items.length; start += limit) {
    const chunk = items.slice(start, start + limit);
    const mapped = await Promise.all(chunk.map((item, offset) => transform(item, start + offset)));
    results.push(...mapped);
  }
  return results;
}

// Runs stages one after another; each stage receives the previous stage's result.
export async function pipeline<T extends readonly unknown[]>(initial: T, stages: readonly ((value: T) => Promise<T>)[]): Promise<T> {
  let value = initial;
  for (const stage of stages) {
    value = await stage(value);
  }
  return value;
}

export function values<T>(report: RunReport<T>): T[] {
  const out: T[] = [];
  for (const outcome of report.outcomes) {
    if (outcome.status === "done") {
      out.push(outcome.value);
    }
  }
  return out;
}
