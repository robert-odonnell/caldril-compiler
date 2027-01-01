export type Term =
  | { readonly kind: "var"; readonly name: string }
  | { readonly kind: "const"; readonly value: string };

export interface Atom {
  readonly predicate: string;
  readonly args: readonly Term[];
}

export type Literal =
  | { readonly kind: "positive"; readonly atom: Atom }
  | { readonly kind: "negative"; readonly atom: Atom }
  | { readonly kind: "distinct"; readonly left: Term; readonly right: Term };

/** A rule, or with an empty body a fact. */
export interface Rule {
  readonly head: Atom;
  readonly body: readonly Literal[];
  readonly line: number;
}

export interface Program {
  readonly rules: readonly Rule[];
  readonly queries: readonly Atom[];
}

export class DatalogSyntaxError extends Error {
  readonly line: number;
  readonly column: number;

  constructor(message: string, line: number, column: number) {
    super(message);
    this.name = "DatalogSyntaxError";
    this.line = line;
    this.column = column;
  }
}

/** A rule that could derive infinitely many facts or read a variable nothing binds. */
export class SafetyError extends Error {
  readonly variable: string;
  readonly line: number;

  constructor(message: string, variable: string, line: number) {
    super(message);
    this.name = "SafetyError";
    this.variable = variable;
    this.line = line;
  }
}

/** A predicate that depends on its own negation, along the cycle of predicates named. */
export class StratificationError extends Error {
  readonly cycle: readonly string[];

  constructor(cycle: readonly string[]) {
    super(`negation in a cycle: ${cycle.join(" -> ")}`);
    this.name = "StratificationError";
    this.cycle = cycle;
  }
}

/** Anonymous variables are numbered apart by the parser under this prefix, which no name can have. */
export const ANONYMOUS = "_#";

export function showTerm(term: Term): string {
  if (term.kind === "const") {
    return term.value;
  }
  return term.name.startsWith(ANONYMOUS) ? "_" : term.name;
}

export function showAtom(atom: Atom): string {
  return `${atom.predicate}(${atom.args.map(showTerm).join(", ")})`;
}

/** The names of the variables among the terms, in order, repeats included. */
export function variablesOf(terms: readonly Term[]): string[] {
  return terms.flatMap((term) => (term.kind === "var" ? [term.name] : []));
}
