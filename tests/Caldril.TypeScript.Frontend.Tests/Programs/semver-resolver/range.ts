import { Scanner, Version } from "./version.ts";
import type { Identifier } from "./version.ts";

export type Operator = "<" | "<=" | ">" | ">=" | "=";

export interface Comparator {
  readonly op: Operator;
  readonly version: Version;
}

/** A version with trailing parts left out or written as `x`: `1`, `1.2`, `1.x`, `*`. */
interface PartialVersion {
  readonly major: number | undefined;
  readonly minor: number | undefined;
  readonly patch: number | undefined;
  readonly prerelease: readonly Identifier[];
}

type Term =
  | { readonly kind: "comparison"; readonly op: "<" | "<=" | ">" | ">="; readonly partial: PartialVersion }
  | { readonly kind: "caret"; readonly partial: PartialVersion }
  | { readonly kind: "tilde"; readonly partial: PartialVersion }
  | { readonly kind: "plain"; readonly partial: PartialVersion };

function floor(partial: PartialVersion): Version {
  return Version.of(partial.major ?? 0, partial.minor ?? 0, partial.patch ?? 0, partial.prerelease);
}

/** The first version past everything the partial covers (1.2 gives 1.3.0); absent for `*` and for a full version. */
function ceiling(partial: PartialVersion): Version | undefined {
  if (partial.major === undefined || partial.patch !== undefined) {
    return undefined;
  }
  return partial.minor === undefined ? Version.of(partial.major + 1, 0, 0) : Version.of(partial.major, partial.minor + 1, 0);
}

function between(low: Version, high: Version | undefined): Comparator[] {
  return high === undefined ? [{ op: ">=", version: low }] : [{ op: ">=", version: low }, { op: "<", version: high }];
}

/** Rewrites one term as plain comparisons against full versions. */
function desugar(term: Term): Comparator[] {
  const partial = term.partial;
  const low = floor(partial);
  switch (term.kind) {
    case "plain":
      return partial.patch !== undefined ? [{ op: "=", version: low }] : between(low, ceiling(partial));
    case "tilde":
      return partial.major === undefined || partial.minor === undefined
        ? between(low, ceiling(partial))
        : between(low, Version.of(partial.major, partial.minor + 1, 0));
    case "caret":
      // The leftmost non-zero part may not change.
      if (partial.major === undefined) {
        return between(low, undefined);
      }
      if (partial.major > 0 || partial.minor === undefined) {
        return between(low, Version.of(partial.major + 1, 0, 0));
      }
      if (partial.minor > 0 || partial.patch === undefined) {
        return between(low, Version.of(0, partial.minor + 1, 0));
      }
      return between(low, Version.of(0, 0, partial.patch + 1));
    case "comparison": {
      const next = ceiling(partial);
      switch (term.op) {
        case ">=":
        case "<":
          return [{ op: term.op, version: low }];
        case ">":
          return next === undefined ? [{ op: ">", version: low }] : [{ op: ">=", version: next }];
        case "<=":
          return next === undefined ? [{ op: "<=", version: low }] : [{ op: "<", version: next }];
        default: {
          const unreachable: never = term.op;
          return unreachable;
        }
      }
    }
    default: {
      const unreachable: never = term;
      return unreachable;
    }
  }
}

/** Each operator as a test of how a version orders against the comparator's version. */
const HOLDS: Record<Operator, (order: number) => boolean> = {
  "<": (order) => order < 0,
  "<=": (order) => order <= 0,
  ">": (order) => order > 0,
  ">=": (order) => order >= 0,
  "=": (order) => order === 0,
};

function isWildcard(c: string): boolean {
  return c === "x" || c === "X" || c === "*";
}

function readPartial(scanner: Scanner): PartialVersion {
  const parts: (number | undefined)[] = [];
  for (const name of ["major", "minor", "patch"]) {
    if (parts.length > 0 && !scanner.eat(".")) {
      break;
    }
    const start = scanner.position;
    if (isWildcard(scanner.peek())) {
      scanner.eat(scanner.peek());
      parts.push(undefined);
    } else {
      const value = scanner.number(name);
      if (parts.includes(undefined)) {
        throw scanner.error(`a ${name} number cannot follow a wildcard`, start);
      }
      parts.push(value);
    }
  }
  const patch = parts.at(2);
  const prerelease = patch !== undefined ? Version.readTags(scanner)[0] : [];
  return { major: parts.at(0), minor: parts.at(1), patch, prerelease };
}

const OPERATORS: readonly Operator[] = [">=", "<=", ">", "<", "="];

function readTerm(scanner: Scanner): Term {
  const start = scanner.position;
  if (scanner.eat("^")) {
    return { kind: "caret", partial: readPartial(scanner) };
  }
  if (scanner.eat("~")) {
    return { kind: "tilde", partial: readPartial(scanner) };
  }
  const op = OPERATORS.find((candidate) => scanner.eat(candidate));
  if (op === undefined || op === "=") {
    return { kind: "plain", partial: readPartial(scanner) };
  }
  const partial = readPartial(scanner);
  if (partial.major === undefined) {
    throw scanner.error(`'${op}' needs a version, not a wildcard`, start);
  }
  return { kind: "comparison", op, partial };
}

export class Range {
  readonly source: string;
  /** Alternatives joined by `||`; a version must satisfy every comparator of one of them. */
  readonly sets: readonly (readonly Comparator[])[];

  private constructor(source: string, sets: readonly (readonly Comparator[])[]) {
    this.source = source;
    this.sets = sets;
  }

  static parse(text: string): Range {
    const scanner = new Scanner(text);
    const sets: Comparator[][] = [];
    do {
      const set: Comparator[] = [];
      scanner.skipSpaces();
      do {
        set.push(...desugar(readTerm(scanner)));
        scanner.skipSpaces();
      } while (!scanner.done && scanner.peek() !== "|");
      sets.push(set);
    } while (scanner.eat("||"));
    if (!scanner.done) {
      throw scanner.error(`unexpected '${scanner.peek()}'`);
    }
    return new Range(text, sets);
  }

  test(version: Version): boolean {
    // A pre-release is only offered when the set names a pre-release of the same release.
    return this.sets.some(
      (set) =>
        set.every((c) => HOLDS[c.op](Version.compare(version, c.version))) &&
        (!version.isPrerelease || set.some((c) => c.version.isPrerelease && c.version.sameTriple(version))),
    );
  }

  toString(): string {
    return this.sets
      .map((set) => set.map((c) => (c.op === "=" ? c.version.toString() : `${c.op}${c.version}`)).join(" "))
      .join(" || ");
  }
}
