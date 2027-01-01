// AC-3 propagation, and backtracking search with minimum-remaining-values ordering and
// forward checking. Each part can be switched off to compare the work it saves.
import type { Problem } from "./csp.ts";

export interface Stats {
  nodes: number; // values tried for a variable
  deadEnds: number; // values rejected at once, by a broken constraint or an emptied domain
  prunings: number; // values removed from domains
  revisions: number; // arcs examined by AC-3
}

export interface Options {
  readonly propagate?: boolean; // run AC-3 before searching (default true)
  readonly forwardCheck?: boolean; // prune the neighbours of each assignment (default true)
  readonly mrv?: boolean; // branch on the variable with the fewest values left (default true)
  readonly keep?: number; // how many solutions to return (default 1); all are counted
  readonly limit?: number; // stop after counting this many solutions
}

export interface Outcome<V, D> {
  readonly count: number;
  readonly solutions: Map<V, D>[];
  readonly stats: Stats;
  readonly emptied: V | undefined; // the variable whose domain AC-3 emptied, if it proved failure
}

interface Arc<V, D> {
  readonly from: V;
  readonly to: V;
  readonly allows: (x: D, y: D) => boolean; // x is from's value
}

// Makes every binary constraint arc consistent: a value stays in a domain only while the
// other end has a value that supports it. Returns a variable left with no values, if any.
export function ac3<V, D>(problem: Problem<V, D>, domains: Map<V, readonly D[]>, stats: Stats): V | undefined {
  const arcs: Arc<V, D>[] = [];
  for (const constraint of problem.constraints) {
    if (constraint.kind === "binary") {
      arcs.push({ from: constraint.a, to: constraint.b, allows: constraint.allows });
      arcs.push({ from: constraint.b, to: constraint.a, allows: (x, y) => constraint.allows(y, x) });
    }
  }
  const queue = [...arcs];
  for (let head = 0; head < queue.length; head++) {
    const arc = queue[head];
    const current = domains.get(arc.from) ?? [];
    const support = domains.get(arc.to) ?? [];
    const kept = current.filter((x) => support.some((y) => arc.allows(x, y)));
    stats.revisions++;
    if (kept.length === current.length) {
      continue;
    }
    stats.prunings += current.length - kept.length;
    domains.set(arc.from, kept);
    if (kept.length === 0) {
      return arc.from;
    }
    for (const other of arcs) {
      if (other.to === arc.from && other.from !== arc.to) {
        queue.push(other);
      }
    }
  }
  return undefined;
}

class Search<V, D> {
  private readonly problem: Problem<V, D>;
  private readonly domains: Map<V, readonly D[]>;
  private readonly options: Options;
  private readonly assignment = new Map<V, D>();
  private readonly trail: [V, readonly D[]][] = []; // domains as they were before each pruning
  readonly stats: Stats;
  readonly solutions: Map<V, D>[] = [];
  count = 0;

  constructor(problem: Problem<V, D>, domains: Map<V, readonly D[]>, options: Options, stats: Stats) {
    this.problem = problem;
    this.domains = domains;
    this.options = options;
    this.stats = stats;
  }

  run(): void {
    const variable = this.choose();
    if (variable === undefined) {
      this.count++;
      if (this.solutions.length < (this.options.keep ?? 1)) {
        this.solutions.push(new Map(this.assignment));
      }
      return;
    }
    for (const value of this.domains.get(variable) ?? []) {
      if (this.count >= (this.options.limit ?? Infinity)) {
        return;
      }
      this.stats.nodes++;
      const mark = this.trail.length;
      this.assignment.set(variable, value);
      if (this.accept(variable, value)) {
        this.run();
      } else {
        this.stats.deadEnds++;
      }
      this.assignment.delete(variable);
      for (let i = this.trail.length - 1; i >= mark; i--) {
        this.domains.set(this.trail[i][0], this.trail[i][1]);
      }
      this.trail.length = mark;
    }
  }

  // The next variable to branch on: the first unassigned one, or with MRV the one with the
  // fewest values left (the earliest declared among equals).
  private choose(): V | undefined {
    let best: V | undefined = undefined;
    let fewest = Infinity;
    for (const variable of this.problem.variables) {
      if (this.assignment.has(variable)) {
        continue;
      }
      const size = (this.domains.get(variable) ?? []).length;
      if (size < fewest) {
        best = variable;
        fewest = size;
      }
      if (!(this.options.mrv ?? true)) {
        break;
      }
    }
    return best;
  }

  // Checks the constraints the new assignment closes, and with forward checking removes
  // from the open neighbours the values it rules out. False when a constraint is broken
  // or a neighbour is left without values.
  private accept(variable: V, value: D): boolean {
    const forward = this.options.forwardCheck ?? true;
    for (const constraint of this.problem.constraintsOn(variable)) {
      switch (constraint.kind) {
        case "binary": {
          const first = constraint.a === variable;
          const other = first ? constraint.b : constraint.a;
          const fits = (theirs: D): boolean => (first ? constraint.allows(value, theirs) : constraint.allows(theirs, value));
          const assigned = this.assignment.get(other);
          if (assigned !== undefined ? !fits(assigned) : forward && !this.prune(other, fits)) {
            return false;
          }
          break;
        }
        case "nary": {
          const open = constraint.scope.filter((member) => !this.assignment.has(member));
          if (open.length === 0) {
            if (!constraint.holds(this.values(constraint.scope))) {
              return false;
            }
          } else if (open.length === 1 && forward) {
            // One variable left: keep only its values that complete the constraint.
            const last = open[0];
            const completes = (candidate: D): boolean => {
              this.assignment.set(last, candidate);
              const holds = constraint.holds(this.values(constraint.scope));
              this.assignment.delete(last);
              return holds;
            };
            if (!this.prune(last, completes)) {
              return false;
            }
          }
          break;
        }
        default: {
          const unreachable: never = constraint;
          return unreachable;
        }
      }
    }
    return true;
  }

  private prune(variable: V, keep: (value: D) => boolean): boolean {
    const current = this.domains.get(variable) ?? [];
    const kept = current.filter(keep);
    if (kept.length < current.length) {
      this.trail.push([variable, current]);
      this.domains.set(variable, kept);
      this.stats.prunings += current.length - kept.length;
    }
    return kept.length > 0;
  }

  private values(scope: readonly V[]): D[] {
    const values: D[] = [];
    for (const variable of scope) {
      const value = this.assignment.get(variable);
      if (value !== undefined) {
        values.push(value);
      }
    }
    return values;
  }
}

export function solve<V, D>(problem: Problem<V, D>, options: Options = {}): Outcome<V, D> {
  const stats: Stats = { nodes: 0, deadEnds: 0, prunings: 0, revisions: 0 };
  const domains = new Map<V, readonly D[]>();
  for (const variable of problem.variables) {
    domains.set(variable, problem.domainOf(variable));
  }
  if (options.propagate ?? true) {
    const emptied = ac3(problem, domains, stats);
    if (emptied !== undefined) {
      return { count: 0, solutions: [], stats, emptied };
    }
  }
  const search = new Search(problem, domains, options, stats);
  search.run();
  return { count: search.count, solutions: search.solutions, stats, emptied: undefined };
}
