import { UnboundSymbolError } from "./errors.ts";

export interface Pair {
  readonly kind: "pair";
  readonly head: Value;
  readonly tail: Value;
}

export interface Primitive {
  readonly kind: "primitive";
  readonly name: string;
  readonly minArgs: number;
  readonly maxArgs?: number; // absent: any number of further arguments
  readonly invoke: (args: readonly Value[]) => Value;
}

export interface Closure {
  readonly kind: "closure";
  /** Empty until a define gives the lambda a name. */
  readonly name: string;
  readonly params: readonly string[];
  readonly body: readonly Value[];
  readonly env: Environment;
}

export type Value =
  | { readonly kind: "number"; readonly value: number }
  | { readonly kind: "string"; readonly value: string }
  | { readonly kind: "boolean"; readonly value: boolean }
  | { readonly kind: "symbol"; readonly name: string }
  | { readonly kind: "nil" }
  | Pair
  | Primitive
  | Closure;

export const NIL: Value = { kind: "nil" };
export const TRUE: Value = { kind: "boolean", value: true };
export const FALSE: Value = { kind: "boolean", value: false };

export function num(value: number): Value {
  return { kind: "number", value };
}
export function str(value: string): Value {
  return { kind: "string", value };
}
export function sym(name: string): Value {
  return { kind: "symbol", name };
}
export function bool(value: boolean): Value {
  return value ? TRUE : FALSE;
}
export function cons(head: Value, tail: Value): Pair {
  return { kind: "pair", head, tail };
}

/** Builds a list of the items, ending in `tail` (the empty list unless a dotted tail is given). */
export function list(items: readonly Value[], tail: Value = NIL): Value {
  let result = tail;
  for (let i = items.length - 1; i >= 0; i--) result = cons(items[i], result);
  return result;
}

/** The elements of a proper list, or undefined when the value is not one. */
export function listItems(value: Value): Value[] | undefined {
  const items: Value[] = [];
  let rest = value;
  while (rest.kind === "pair") {
    items.push(rest.head);
    rest = rest.tail;
  }
  return rest.kind === "nil" ? items : undefined;
}

/** Everything but #f counts as true. */
export function isTruthy(value: Value): boolean {
  return value.kind !== "boolean" || value.value;
}

/** eq?: the same object, or the same atom. */
export function isIdentical(a: Value, b: Value): boolean {
  if (a.kind === "number" && b.kind === "number") return a.value === b.value;
  if (a.kind === "string" && b.kind === "string") return a.value === b.value;
  if (a.kind === "boolean" && b.kind === "boolean") return a.value === b.value;
  if (a.kind === "symbol" && b.kind === "symbol") return a.name === b.name;
  return a === b || (a.kind === "nil" && b.kind === "nil");
}

/** The printer: for data, text that the reader accepts back. */
export function show(value: Value): string {
  switch (value.kind) {
    case "number":
      return value.value === 0 ? "0" : String(value.value);
    case "string":
      return `"${value.value.replaceAll("\\", "\\\\").replaceAll("\"", "\\\"").replaceAll("\n", "\\n").replaceAll("\t", "\\t")}"`;
    case "boolean":
      return value.value ? "#t" : "#f";
    case "symbol":
      return value.name;
    case "nil":
      return "()";
    case "pair": {
      const parts: string[] = [];
      let rest: Value = value;
      while (rest.kind === "pair") {
        parts.push(show(rest.head));
        rest = rest.tail;
      }
      if (rest.kind !== "nil") parts.push(".", show(rest));
      return `(${parts.join(" ")})`;
    }
    case "primitive":
      return `#<primitive ${value.name}>`;
    case "closure":
      return value.name === "" ? "#<lambda>" : `#<lambda ${value.name}>`;
    default: {
      const unreachable: never = value;
      return unreachable;
    }
  }
}

/** A value as an error message names it: its type, then the value itself. */
export function describe(value: Value): string {
  if (value.kind === "nil") return "the empty list";
  return `${value.kind === "primitive" || value.kind === "closure" ? "procedure" : value.kind} ${show(value)}`;
}

/** A lexical scope: its own bindings and the scope it was created in. */
export class Environment {
  private readonly bindings = new Map<string, Value>();
  private readonly parent: Environment | undefined;

  constructor(parent?: Environment) {
    this.parent = parent;
  }

  define(name: string, value: Value): void {
    this.bindings.set(name, value);
  }

  lookup(name: string): Value {
    const value = this.bindings.get(name);
    if (value !== undefined) return value;
    if (this.parent === undefined) throw new UnboundSymbolError(name);
    return this.parent.lookup(name);
  }

  /** set!: changes the nearest existing binding. */
  assign(name: string, value: Value): void {
    if (this.bindings.has(name)) this.bindings.set(name, value);
    else if (this.parent === undefined) throw new UnboundSymbolError(name);
    else this.parent.assign(name, value);
  }
}
