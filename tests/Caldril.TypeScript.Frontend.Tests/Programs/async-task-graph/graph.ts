// What an action sees of the build: its declared inputs and its dependencies' outputs.
export interface ActionContext {
  readonly task: string;
  readonly attempt: number;
  readonly deps: readonly string[];
  input(name: string): string;
  output(dependency: string): string;
}

// An action produces the task's output artifact, here a line of text.
export type Action = (context: ActionContext) => Promise<string>;

export interface TaskSpec {
  readonly name: string;
  readonly deps: readonly string[];
  // Workspace files the task reads; with the dependencies they decide its cache key.
  readonly inputs: readonly string[];
  // Simulated ticks one attempt takes.
  readonly cost: number;
  readonly action: Action;
}

export class GraphError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "GraphError";
  }
}

export class UnknownDependencyError extends GraphError {
  readonly task: string;
  readonly dependency: string;

  constructor(task: string, dependency: string) {
    super(`task '${task}' depends on '${dependency}', which is not declared`);
    this.name = "UnknownDependency";
    this.task = task;
    this.dependency = dependency;
  }
}

export class CycleError extends GraphError {
  // The tasks around the cycle, the first one repeated at the end.
  readonly path: readonly string[];

  constructor(path: readonly string[]) {
    super(`dependency cycle: ${path.join(" -> ")}`);
    this.name = "Cycle";
    this.path = path;
  }
}

export class MissingInputError extends GraphError {
  readonly task: string;
  readonly input: string;

  constructor(task: string, input: string) {
    super(`task '${task}' reads '${input}', which is not in the workspace`);
    this.name = "MissingInput";
    this.task = task;
    this.input = input;
  }
}

// A failure worth another attempt, and one that is not.
export class TransientError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "TransientError";
  }
}

export class ActionError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "ActionError";
  }
}

export class TaskGraph {
  private readonly specs = new Map<string, TaskSpec>();
  // Every task after its dependencies; the same order for the same declarations.
  private readonly order: string[];

  constructor(specs: readonly TaskSpec[]) {
    for (const spec of specs) {
      if (this.specs.has(spec.name)) {
        throw new GraphError(`task '${spec.name}' is declared twice`);
      }
      this.specs.set(spec.name, spec);
    }
    for (const spec of specs) {
      for (const dependency of spec.deps) {
        if (!this.specs.has(dependency)) {
          throw new UnknownDependencyError(spec.name, dependency);
        }
      }
    }
    this.order = this.sort();
  }

  get names(): string[] {
    return [...this.specs.keys()].sort();
  }

  get topological(): readonly string[] {
    return this.order;
  }

  task(name: string): TaskSpec {
    const spec = this.specs.get(name);
    if (spec === undefined) {
      throw new GraphError(`no task '${name}'`);
    }
    return spec;
  }

  // Depth-first from each task in name order. Meeting a task that is still open
  // closes a cycle: the trail from that task on is its path.
  private sort(): string[] {
    const state = new Map<string, "open" | "closed">();
    const order: string[] = [];
    const trail: string[] = [];
    const visit = (name: string): void => {
      const seen = state.get(name);
      if (seen === "closed") {
        return;
      }
      if (seen === "open") {
        throw new CycleError([...trail.slice(trail.indexOf(name)), name]);
      }
      state.set(name, "open");
      trail.push(name);
      for (const dependency of this.task(name).deps) {
        visit(dependency);
      }
      trail.pop();
      state.set(name, "closed");
      order.push(name);
    };
    for (const name of this.names) {
      visit(name);
    }
    return order;
  }

  // Wave 0 holds the tasks without dependencies; every other task is one wave after
  // the latest of its dependencies. Within a wave, tasks are in name order.
  waves(): string[][] {
    const level = new Map<string, number>();
    const waves: string[][] = [];
    for (const name of this.order) {
      let depth = 0;
      for (const dependency of this.task(name).deps) {
        depth = Math.max(depth, (level.get(dependency) ?? 0) + 1);
      }
      level.set(name, depth);
      if (depth === waves.length) {
        waves.push([]);
      }
      waves[depth].push(name);
    }
    return waves.map((wave) => wave.sort());
  }

  // The tasks that read the input file, and everything downstream of them, in name order.
  affectedBy(input: string): string[] {
    const affected = new Set<string>();
    for (const name of this.order) {
      const spec = this.task(name);
      if (spec.inputs.includes(input) || spec.deps.some((dependency) => affected.has(dependency))) {
        affected.add(name);
      }
    }
    return [...affected].sort();
  }
}
