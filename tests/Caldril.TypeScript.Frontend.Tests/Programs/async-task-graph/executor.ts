import { ActionError, MissingInputError, TransientError } from "./graph.ts";
import type { ActionContext, TaskGraph, TaskSpec } from "./graph.ts";

export type TaskResult =
  | { readonly status: "ran"; readonly task: string; readonly hash: string; readonly output: string; readonly attempts: number; readonly ticks: number }
  | { readonly status: "cached"; readonly task: string; readonly hash: string; readonly output: string }
  | { readonly status: "failed"; readonly task: string; readonly error: string; readonly attempts: number; readonly ticks: number }
  | { readonly status: "skipped"; readonly task: string; readonly blockedBy: string };

export type TaskStatus = TaskResult["status"];

export function ticksOf(result: TaskResult): number {
  return result.status === "ran" || result.status === "failed" ? result.ticks : 0;
}

export interface WaveReport {
  readonly index: number;
  // The simulated time the wave started at, and how long its slowest task took.
  readonly start: number;
  readonly duration: number;
  readonly results: readonly TaskResult[];
}

export class RunReport {
  readonly waves: readonly WaveReport[];
  readonly hashes: ReadonlyMap<string, string>;
  // The longest chain of dependent tasks by ticks spent, and its length.
  readonly criticalPath: readonly string[];
  readonly criticalTicks: number;

  constructor(waves: readonly WaveReport[], hashes: ReadonlyMap<string, string>, critical: [string[], number]) {
    this.waves = waves;
    this.hashes = hashes;
    this.criticalPath = critical[0];
    this.criticalTicks = critical[1];
  }

  get results(): TaskResult[] {
    return this.waves.flatMap((wave) => wave.results);
  }

  // The names of the tasks that ended with the status, in name order.
  withStatus(status: TaskStatus): string[] {
    return this.results.filter((result) => result.status === status).map((result) => result.task).sort();
  }

  // Wall-clock ticks (waves run their tasks side by side) and the ticks of all the work.
  get elapsed(): number {
    return this.waves.reduce((sum, wave) => sum + wave.duration, 0);
  }

  get work(): number {
    return this.results.reduce((sum, result) => sum + ticksOf(result), 0);
  }

  result(task: string): TaskResult | undefined {
    return this.results.find((result) => result.task === task);
  }
}

// FNV-1a over the text's characters, as eight hex digits.
export function fnv1a(text: string): string {
  let hash = 0x811c9dc5;
  for (const ch of text) {
    hash = Math.imul(hash ^ (ch.codePointAt(0) ?? 0), 0x01000193) >>> 0;
  }
  return hash.toString(16).padStart(8, "0");
}

class TaskContext implements ActionContext {
  readonly task: string;
  readonly attempt: number;
  readonly deps: readonly string[];
  private readonly spec: TaskSpec;
  private readonly workspace: ReadonlyMap<string, string>;
  private readonly outputs: ReadonlyMap<string, string>;

  constructor(spec: TaskSpec, attempt: number, workspace: ReadonlyMap<string, string>, outputs: ReadonlyMap<string, string>) {
    this.task = spec.name;
    this.attempt = attempt;
    this.deps = spec.deps;
    this.spec = spec;
    this.workspace = workspace;
    this.outputs = outputs;
  }

  input(name: string): string {
    const content = this.spec.inputs.includes(name) ? this.workspace.get(name) : undefined;
    if (content === undefined) {
      throw new ActionError(`${this.task} read '${name}', which is not one of its inputs`);
    }
    return content;
  }

  output(dependency: string): string {
    const output = this.spec.deps.includes(dependency) ? this.outputs.get(dependency) : undefined;
    if (output === undefined) {
      throw new ActionError(`${this.task} used the output of '${dependency}', which is not one of its dependencies`);
    }
    return output;
  }
}

export class Executor {
  private readonly graph: TaskGraph;
  // Outputs by content hash. A hash covers the task's name, its inputs' contents and its
  // dependencies' hashes, so one entry answers every later run with the same contents.
  private readonly cache = new Map<string, string>();
  private attemptLimit = 3;

  constructor(graph: TaskGraph) {
    this.graph = graph;
  }

  get maxAttempts(): number {
    return this.attemptLimit;
  }

  set maxAttempts(limit: number) {
    if (!Number.isInteger(limit) || limit < 1) {
      throw new RangeError("a task needs at least one attempt");
    }
    this.attemptLimit = limit;
  }

  get cacheSize(): number {
    return this.cache.size;
  }

  hashes(workspace: ReadonlyMap<string, string>): Map<string, string> {
    const hashes = new Map<string, string>();
    for (const name of this.graph.topological) {
      const spec = this.graph.task(name);
      const parts = [name];
      for (const input of spec.inputs) {
        const content = workspace.get(input);
        if (content === undefined) {
          throw new MissingInputError(name, input);
        }
        parts.push(`${input}=${content}`);
      }
      for (const dependency of spec.deps) {
        parts.push(`${dependency}@${hashes.get(dependency) ?? ""}`);
      }
      hashes.set(name, fnv1a(parts.join("\n")));
    }
    return hashes;
  }

  // Runs one task of a wave. It only reads what earlier waves left behind and returns
  // its result: the caller records it after the wave is joined.
  private async settle(
    spec: TaskSpec,
    hash: string,
    blockedBy: string | undefined,
    workspace: ReadonlyMap<string, string>,
    outputs: ReadonlyMap<string, string>,
  ): Promise<TaskResult> {
    if (blockedBy !== undefined) {
      return { status: "skipped", task: spec.name, blockedBy };
    }
    const cached = this.cache.get(hash);
    if (cached !== undefined) {
      return { status: "cached", task: spec.name, hash, output: cached };
    }
    for (let attempt = 1; ; attempt++) {
      try {
        const output = await spec.action(new TaskContext(spec, attempt, workspace, outputs));
        return { status: "ran", task: spec.name, hash, output, attempts: attempt, ticks: spec.cost * attempt };
      } catch (error) {
        if (!(error instanceof TransientError) && !(error instanceof ActionError)) {
          throw error;
        }
        if (error instanceof ActionError || attempt === this.attemptLimit) {
          const reason = `${error.name}: ${error.message}`;
          return { status: "failed", task: spec.name, error: reason, attempts: attempt, ticks: spec.cost * attempt };
        }
      }
    }
  }

  // Runs the graph wave by wave. Every wave is joined before its results are recorded
  // and reported, so what a run prints does not depend on how the tasks interleave.
  async run(workspace: ReadonlyMap<string, string>, onWave: (wave: WaveReport) => void): Promise<RunReport> {
    const hashes = this.hashes(workspace);
    const outputs = new Map<string, string>();
    const unfinished = new Set<string>();
    const spent = new Map<string, number>();
    const waves: WaveReport[] = [];
    let clock = 0;
    for (const names of this.graph.waves()) {
      const pending = names.map((name) => {
        const spec = this.graph.task(name);
        const blockedBy = spec.deps.find((dependency) => unfinished.has(dependency));
        return this.settle(spec, hashes.get(name) ?? "", blockedBy, workspace, outputs);
      });
      const results = await Promise.all(pending);
      for (const result of results) {
        if (result.status === "ran" || result.status === "cached") {
          this.cache.set(result.hash, result.output);
          outputs.set(result.task, result.output);
        } else {
          unfinished.add(result.task);
        }
        spent.set(result.task, ticksOf(result));
      }
      const duration = results.reduce((longest, result) => Math.max(longest, ticksOf(result)), 0);
      const wave = { index: waves.length + 1, start: clock, duration, results };
      waves.push(wave);
      onWave(wave);
      clock += duration;
    }
    return new RunReport(waves, hashes, this.criticalPath(spent));
  }

  // Each task finishes no earlier than its slowest dependency chain plus its own ticks.
  private criticalPath(spent: ReadonlyMap<string, number>): [string[], number] {
    const finish = new Map<string, number>();
    const via = new Map<string, string>();
    let last: string | undefined = undefined;
    let longest = 0;
    for (const name of this.graph.topological) {
      let ready = 0;
      for (const dependency of this.graph.task(name).deps) {
        const done = finish.get(dependency) ?? 0;
        if (done > ready) {
          ready = done;
          via.set(name, dependency);
        }
      }
      const done = ready + (spent.get(name) ?? 0);
      finish.set(name, done);
      if (done > longest) {
        longest = done;
        last = name;
      }
    }
    const path: string[] = [];
    while (last !== undefined) {
      path.unshift(last);
      last = via.get(last);
    }
    return [path, longest];
  }
}
