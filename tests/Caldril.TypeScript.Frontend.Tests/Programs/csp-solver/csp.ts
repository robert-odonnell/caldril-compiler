// A finite-domain constraint problem: variables of type V, each with a domain of values of
// type D, and constraints given as closures over those values.

export interface BinaryConstraint<V, D> {
  readonly kind: "binary";
  readonly name: string;
  readonly a: V;
  readonly b: V;
  readonly allows: (x: D, y: D) => boolean; // x is a's value, y is b's
}

export interface NaryConstraint<V, D> {
  readonly kind: "nary";
  readonly name: string;
  readonly scope: readonly V[];
  readonly holds: (values: readonly D[]) => boolean; // values in scope order
}

export type Constraint<V, D> = BinaryConstraint<V, D> | NaryConstraint<V, D>;

export type CspErrorKind = "unknown-variable" | "duplicate-variable" | "empty-domain" | "repeated-variable" | "bad-word";

export class CspError extends Error {
  readonly kind: CspErrorKind;
  readonly variable: string;

  constructor(kind: CspErrorKind, variable: string, where: string) {
    super(`${kind} ${variable} in ${where}`);
    this.name = "CspError";
    this.kind = kind;
    this.variable = variable;
  }
}

export class Problem<V, D> {
  readonly name: string;
  private readonly describe: (variable: V) => string;
  private readonly order: V[] = [];
  private readonly domains = new Map<V, readonly D[]>();
  private readonly all: Constraint<V, D>[] = [];
  private readonly touching = new Map<V, Constraint<V, D>[]>();

  constructor(name: string, describe: (variable: V) => string) {
    this.name = name;
    this.describe = describe;
  }

  get variables(): readonly V[] {
    return this.order;
  }

  get constraints(): readonly Constraint<V, D>[] {
    return this.all;
  }

  addVariable(variable: V, domain: readonly D[]): void {
    if (this.domains.has(variable)) {
      throw new CspError("duplicate-variable", this.describe(variable), this.name);
    }
    if (domain.length === 0) {
      throw new CspError("empty-domain", this.describe(variable), this.name);
    }
    this.order.push(variable);
    this.domains.set(variable, domain);
    this.touching.set(variable, []);
  }

  addVariables(variables: readonly V[], domain: readonly D[]): void {
    for (const variable of variables) {
      this.addVariable(variable, domain);
    }
  }

  domainOf(variable: V): readonly D[] {
    return this.domains.get(variable) ?? [];
  }

  constraintsOn(variable: V): readonly Constraint<V, D>[] {
    return this.touching.get(variable) ?? [];
  }

  // Keeps only the values of one variable that pass a test: a unary constraint, applied at once.
  restrict(variable: V, keep: (value: D) => boolean): void {
    this.attach(variable, "restrict");
    const kept = this.domainOf(variable).filter(keep);
    if (kept.length === 0) {
      throw new CspError("empty-domain", this.describe(variable), "restrict");
    }
    this.domains.set(variable, kept);
  }

  binary(a: V, b: V, allows: (x: D, y: D) => boolean, name?: string): void {
    const label = name ?? `${this.describe(a)}~${this.describe(b)}`;
    if (a === b) {
      throw new CspError("repeated-variable", this.describe(a), label);
    }
    const constraint: Constraint<V, D> = { kind: "binary", name: label, a, b, allows };
    this.attach(a, label).push(constraint);
    this.attach(b, label).push(constraint);
    this.all.push(constraint);
  }

  nary(scope: readonly V[], holds: (values: readonly D[]) => boolean, name: string): void {
    const constraint: Constraint<V, D> = { kind: "nary", name, scope, holds };
    const seen = new Set<V>();
    for (const variable of scope) {
      if (seen.has(variable)) {
        throw new CspError("repeated-variable", this.describe(variable), name);
      }
      seen.add(variable);
      this.attach(variable, name).push(constraint);
    }
    this.all.push(constraint);
  }

  // Pairwise difference, as binary constraints so that arc consistency can use them.
  allDifferent(variables: readonly V[]): void {
    for (let i = 0; i < variables.length; i++) {
      for (let j = i + 1; j < variables.length; j++) {
        this.binary(variables[i], variables[j], (x, y) => x !== y);
      }
    }
  }

  // The names of the constraints a complete assignment breaks: an independent check of a solution.
  violations(assignment: ReadonlyMap<V, D>): string[] {
    const value = (variable: V): D => {
      const found = assignment.get(variable);
      if (found === undefined) {
        throw new CspError("unknown-variable", this.describe(variable), "assignment");
      }
      return found;
    };
    const broken: string[] = [];
    for (const constraint of this.all) {
      const ok =
        constraint.kind === "binary"
          ? constraint.allows(value(constraint.a), value(constraint.b))
          : constraint.holds(constraint.scope.map(value));
      if (!ok) {
        broken.push(constraint.name);
      }
    }
    return broken;
  }

  private attach(variable: V, where: string): Constraint<V, D>[] {
    const list = this.touching.get(variable);
    if (list === undefined) {
      throw new CspError("unknown-variable", this.describe(variable), where);
    }
    return list;
  }
}
