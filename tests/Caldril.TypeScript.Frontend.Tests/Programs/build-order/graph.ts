export class CycleError extends Error {
  readonly cycle: readonly string[];

  constructor(cycle: readonly string[]) {
    super("dependency cycle: " + cycle.join(" -> "));
    this.name = "CycleError";
    this.cycle = cycle;
  }
}

export class MissingTargetError extends Error {
  readonly target: string;
  readonly requiredBy: string;

  constructor(target: string, requiredBy: string) {
    super(requiredBy + " depends on " + target + ", which is not defined");
    this.name = "MissingTargetError";
    this.target = target;
    this.requiredBy = requiredBy;
  }
}

export interface Target {
  readonly name: string;
  readonly dependsOn: readonly string[];
  readonly cost: number;
}

export interface Schedule {
  readonly waves: readonly (readonly string[])[];
  readonly finishAt: ReadonlyMap<string, number>;
  readonly criticalPath: readonly string[];
  readonly totalCost: number;
}

export class DependencyGraph {
  private readonly targets = new Map<string, Target>();
  private readonly dependents = new Map<string, string[]>();

  add(name: string, cost: number, ...dependsOn: string[]): this {
    if (this.targets.has(name)) {
      throw new Error("target " + name + " is defined twice");
    }
    this.targets.set(name, { name, dependsOn, cost });
    if (!this.dependents.has(name)) {
      this.dependents.set(name, []);
    }
    for (const dependency of dependsOn) {
      const list = this.dependents.get(dependency);
      if (list === undefined) {
        this.dependents.set(dependency, [name]);
      } else {
        list.push(name);
      }
    }
    return this;
  }

  get size(): number {
    return this.targets.size;
  }

  validate(): void {
    for (const target of this.targets.values()) {
      for (const dependency of target.dependsOn) {
        if (!this.targets.has(dependency)) {
          throw new MissingTargetError(dependency, target.name);
        }
      }
    }
  }

  private target(name: string): Target {
    const target = this.targets.get(name);
    if (target === undefined) {
      throw new Error("unknown target " + name);
    }
    return target;
  }

  // Kahn's algorithm. Ready targets are taken in name order, so the result does not
  // depend on the order the targets were added in.
  order(): string[] {
    this.validate();
    const waiting = new Map<string, number>();
    for (const target of this.targets.values()) {
      waiting.set(target.name, target.dependsOn.length);
    }
    const ready = Array.from(this.targets.values())
      .filter((target) => target.dependsOn.length === 0)
      .map((target) => target.name)
      .sort();
    const result: string[] = [];
    while (ready.length > 0) {
      const name = ready.shift();
      if (name === undefined) {
        break;
      }
      result.push(name);
      const freed: string[] = [];
      for (const dependent of this.dependents.get(name) ?? []) {
        const left = (waiting.get(dependent) ?? 0) - 1;
        waiting.set(dependent, left);
        if (left === 0) {
          freed.push(dependent);
        }
      }
      if (freed.length > 0) {
        ready.push(...freed);
        ready.sort();
      }
    }
    if (result.length < this.targets.size) {
      throw new CycleError(this.findCycle());
    }
    return result;
  }

  // Depth-first search with three colours; returns the first cycle found, closed.
  findCycle(): string[] {
    const state = new Map<string, "visiting" | "done">();
    const path: string[] = [];
    const visit = (name: string): string[] | undefined => {
      const seen = state.get(name);
      if (seen === "done") {
        return undefined;
      }
      if (seen === "visiting") {
        return [...path.slice(path.indexOf(name)), name];
      }
      state.set(name, "visiting");
      path.push(name);
      for (const dependency of this.target(name).dependsOn) {
        if (this.targets.has(dependency)) {
          const cycle = visit(dependency);
          if (cycle !== undefined) {
            return cycle;
          }
        }
      }
      path.pop();
      state.set(name, "done");
      return undefined;
    };
    for (const name of Array.from(this.targets.keys()).sort()) {
      const cycle = visit(name);
      if (cycle !== undefined) {
        return cycle;
      }
    }
    return [];
  }

  // Everything `name` needs, directly or not, in build order.
  closure(name: string): string[] {
    const needed = new Set<string>();
    const walk = (current: string): void => {
      if (needed.has(current)) {
        return;
      }
      needed.add(current);
      for (const dependency of this.target(current).dependsOn) {
        walk(dependency);
      }
    };
    walk(name);
    return this.order().filter((candidate) => needed.has(candidate));
  }

  // Everything that must be rebuilt when `name` changes.
  affectedBy(name: string): string[] {
    this.target(name);
    const affected = new Set<string>([name]);
    const queue = [name];
    while (queue.length > 0) {
      const current = queue.shift();
      if (current === undefined) {
        break;
      }
      for (const dependent of this.dependents.get(current) ?? []) {
        if (!affected.has(dependent)) {
          affected.add(dependent);
          queue.push(dependent);
        }
      }
    }
    return this.order().filter((candidate) => affected.has(candidate));
  }

  schedule(): Schedule {
    const order = this.order();
    const finishAt = new Map<string, number>();
    const level = new Map<string, number>();
    const cameFrom = new Map<string, string>();
    for (const name of order) {
      const target = this.target(name);
      let start = 0;
      let depth = 0;
      for (const dependency of target.dependsOn) {
        const finished = finishAt.get(dependency) ?? 0;
        if (finished > start) {
          start = finished;
          cameFrom.set(name, dependency);
        }
        depth = Math.max(depth, (level.get(dependency) ?? 0) + 1);
      }
      finishAt.set(name, start + target.cost);
      level.set(name, depth);
    }
    const waves: string[][] = [];
    for (const name of order) {
      const depth = level.get(name) ?? 0;
      while (waves.length <= depth) {
        waves.push([]);
      }
      const wave = waves.at(depth);
      if (wave === undefined) throw new Error("Missing build wave");
      wave.push(name);
    }
    let last = "";
    let latest = -1;
    for (const [name, finished] of finishAt) {
      if (finished > latest) {
        latest = finished;
        last = name;
      }
    }
    const criticalPath: string[] = [];
    let cursor: string | undefined = last === "" ? undefined : last;
    while (cursor !== undefined) {
      criticalPath.unshift(cursor);
      cursor = cameFrom.get(cursor);
    }
    let totalCost = 0;
    for (const target of this.targets.values()) {
      totalCost += target.cost;
    }
    return { waves, finishAt, criticalPath, totalCost };
  }
}
