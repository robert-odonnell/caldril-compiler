import { checkSafety, stratify } from "./stratify.ts";
import { ANONYMOUS, variablesOf } from "./terms.ts";
import type { Atom, Literal, Program, Rule, Term } from "./terms.ts";

type Row = readonly string[];
type Bindings = ReadonlyMap<string, string>;

/** A set of rows that remembers the order they arrived in. */
class Relation {
  readonly rows: Row[] = [];
  private readonly keys = new Set<string>();

  has(row: Row): boolean {
    return this.keys.has(row.join("\t"));
  }

  add(row: Row): boolean {
    if (this.has(row)) {
      return false;
    }
    this.keys.add(row.join("\t"));
    this.rows.push(row);
    return true;
  }
}

function relationIn(relations: Map<string, Relation>, name: string): Relation {
  let relation = relations.get(name);
  if (relation === undefined) {
    relation = new Relation();
    relations.set(name, relation);
  }
  return relation;
}

/** The bindings extended so that the arguments equal the row, or nothing when they cannot. */
function unify(args: readonly Term[], row: Row, bindings: Bindings): Bindings | undefined {
  const extended = new Map(bindings);
  for (let i = 0; i < args.length; i++) {
    const arg = args[i];
    const value = arg.kind === "const" ? arg.value : extended.get(arg.name);
    if (value === undefined && arg.kind === "var") {
      extended.set(arg.name, row[i]);
    } else if (value !== row[i]) {
      return undefined;
    }
  }
  return extended;
}

/** The constant a term stands for. Safety guarantees that its variable is bound where this is asked. */
function valueOf(term: Term, bindings: Bindings): string {
  const value = term.kind === "const" ? term.value : bindings.get(term.name);
  if (value === undefined) {
    throw new Error("unbound variable in a checked rule");
  }
  return value;
}

export interface StratumReport {
  readonly predicates: readonly string[];
  /** The number of new facts found in each iteration; the last is zero. */
  readonly rounds: readonly number[];
}

export class Engine {
  readonly reports: StratumReport[] = [];
  private readonly relations = new Map<string, Relation>();

  /** Checks the program and evaluates it bottom-up, one stratum after another. */
  constructor(program: Program) {
    program.rules.forEach(checkSafety);
    const strata = stratify(program.rules);
    for (let level = 0; level < strata.size; level++) {
      const predicates = [...strata.keys()].filter((name) => strata.get(name) === level);
      const rules = program.rules.filter((rule) => predicates.includes(rule.head.predicate));
      if (predicates.length > 0) {
        this.reports.push({ predicates, rounds: this.evaluate(rules) });
      }
    }
  }

  /** The stored predicates with their fact counts, in the order they were first used. */
  sizes(): [string, number][] {
    return Array.from(this.relations, ([name, relation]): [string, number] => [name, relation.rows.length]);
  }

  /** The distinct answers to a query, each as `X=a, Y=b`, sorted. A ground query answers "" when it holds. */
  query(atom: Atom): string[] {
    const names = [...new Set(variablesOf(atom.args))].filter((name) => !name.startsWith(ANONYMOUS));
    const answers = new Set<string>();
    this.solve([{ kind: "positive", atom }], 0, new Map<string, string>(), -1, undefined, (bindings) => {
      answers.add(names.map((name) => `${name}=${bindings.get(name) ?? "?"}`).join(", "));
    });
    return [...answers].sort();
  }

  /**
   * Semi-naive evaluation. The first iteration applies every rule to what is known. Each later one
   * applies a rule once per positive literal, reading for it only the facts the previous iteration found.
   */
  private evaluate(rules: readonly Rule[]): number[] {
    const rounds: number[] = [];
    let delta = new Map<string, Relation>();
    for (;;) {
      const fresh = new Map<string, Relation>();
      for (const rule of rules) {
        const positive = rule.body.filter((literal) => literal.kind === "positive");
        const body = [...positive, ...rule.body.filter((literal) => literal.kind !== "positive")];
        const derive = (deltaAt: number, source: Relation | undefined): void => {
          this.solve(body, 0, new Map<string, string>(), deltaAt, source, (bindings) => {
            const row = rule.head.args.map((arg) => valueOf(arg, bindings));
            if (!relationIn(this.relations, rule.head.predicate).has(row)) {
              relationIn(fresh, rule.head.predicate).add(row);
            }
          });
        };
        if (rounds.length === 0) {
          derive(-1, undefined);
        }
        positive.forEach((literal, index) => {
          const source = literal.kind === "positive" ? delta.get(literal.atom.predicate) : undefined;
          if (source !== undefined) {
            derive(index, source);
          }
        });
      }
      let added = 0;
      for (const [name, relation] of fresh) {
        relation.rows.forEach((row) => relationIn(this.relations, name).add(row));
        added += relation.rows.length;
      }
      rounds.push(added);
      if (added === 0) {
        return rounds;
      }
      delta = fresh;
    }
  }

  /** Calls `emit` with every binding under which the body from `at` on holds. Literal `deltaAt` reads `delta`. */
  private solve(
    body: readonly Literal[], at: number, bindings: Bindings, deltaAt: number, delta: Relation | undefined,
    emit: (bindings: Bindings) => void,
  ): void {
    if (at === body.length) {
      emit(bindings);
      return;
    }
    const literal = body[at];
    let holds = false;
    if (literal.kind === "positive") {
      const source = at === deltaAt && delta !== undefined ? delta : relationIn(this.relations, literal.atom.predicate);
      for (const row of source.rows) {
        const extended = unify(literal.atom.args, row, bindings);
        if (extended !== undefined) {
          this.solve(body, at + 1, extended, deltaAt, delta, emit);
        }
      }
    } else if (literal.kind === "negative") {
      const row = literal.atom.args.map((arg) => valueOf(arg, bindings));
      holds = !relationIn(this.relations, literal.atom.predicate).has(row);
    } else {
      holds = valueOf(literal.left, bindings) !== valueOf(literal.right, bindings);
    }
    if (holds) {
      this.solve(body, at + 1, bindings, deltaAt, delta, emit);
    }
  }
}
