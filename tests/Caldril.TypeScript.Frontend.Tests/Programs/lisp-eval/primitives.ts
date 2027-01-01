import { DivisionByZeroError, TypeMismatchError, UserError } from "./errors.ts";
import { bool, cons, describe, isIdentical, list, listItems, num, show, str } from "./values.ts";
import type { Environment, Pair, Value } from "./values.ts";

type Implementation = (args: readonly Value[]) => Value;

function numberOf(value: Value, operation: string): number {
  if (value.kind !== "number") throw new TypeMismatchError(operation, "a number", describe(value));
  return value.value;
}

function stringOf(value: Value, operation: string): string {
  if (value.kind !== "string") throw new TypeMismatchError(operation, "a string", describe(value));
  return value.value;
}

function pairOf(value: Value, operation: string): Pair {
  if (value.kind !== "pair") throw new TypeMismatchError(operation, "a pair", describe(value));
  return value;
}

/** (< a b c) holds when every neighbouring pair is in order. */
function comparison(name: string, holds: (a: number, b: number) => boolean): Implementation {
  return (args) => {
    const numbers = args.map((arg) => numberOf(arg, name));
    return bool(numbers.every((n, i) => i === 0 || holds(numbers[i - 1], n)));
  };
}

function division(name: string, divide: (a: number, b: number) => number): Implementation {
  return (args) => {
    const divisor = numberOf(args[1], name);
    if (divisor === 0) throw new DivisionByZeroError(name);
    return num(divide(numberOf(args[0], name), divisor));
  };
}

/** Binds the built-in procedures. The evaluator checks the argument count before it calls one. */
export function installPrimitives(env: Environment): void {
  const define = (name: string, minArgs: number, maxArgs: number | undefined, invoke: Implementation): void => {
    env.define(name, { kind: "primitive", name, minArgs, maxArgs, invoke });
  };
  const test = (name: string, holds: (value: Value) => boolean): void => {
    define(name, 1, 1, (args) => bool(holds(args[0])));
  };

  define("+", 0, undefined, (args) => num(args.reduce((sum, arg) => sum + numberOf(arg, "+"), 0)));
  define("*", 0, undefined, (args) => num(args.reduce((product, arg) => product * numberOf(arg, "*"), 1)));
  define("-", 1, undefined, (args) => {
    const first = numberOf(args[0], "-");
    return num(args.length === 1 ? -first : args.slice(1).reduce((rest, arg) => rest - numberOf(arg, "-"), first));
  });
  define("quotient", 2, 2, division("quotient", (a, b) => Math.trunc(a / b)));
  define("remainder", 2, 2, division("remainder", (a, b) => a % b));
  define("=", 2, undefined, comparison("=", (a, b) => a === b));
  define("<", 2, undefined, comparison("<", (a, b) => a < b));
  define(">", 2, undefined, comparison(">", (a, b) => a > b));
  define("<=", 2, undefined, comparison("<=", (a, b) => a <= b));
  define(">=", 2, undefined, comparison(">=", (a, b) => a >= b));

  define("cons", 2, 2, (args) => cons(args[0], args[1]));
  define("car", 1, 1, (args) => pairOf(args[0], "car").head);
  define("cdr", 1, 1, (args) => pairOf(args[0], "cdr").tail);
  define("list", 0, undefined, (args) => list(args));
  define("length", 1, 1, (args) => {
    const items = listItems(args[0]);
    if (items === undefined) throw new TypeMismatchError("length", "a list", describe(args[0]));
    return num(items.length);
  });
  test("null?", (value) => value.kind === "nil");
  test("pair?", (value) => value.kind === "pair");
  test("number?", (value) => value.kind === "number");
  test("symbol?", (value) => value.kind === "symbol");
  test("not", (value) => value.kind === "boolean" && !value.value);
  define("eq?", 2, 2, (args) => bool(isIdentical(args[0], args[1])));
  define("string-append", 0, undefined, (args) => str(args.map((arg) => stringOf(arg, "string-append")).join("")));
  define("number->string", 1, 1, (args) => str(show(num(numberOf(args[0], "number->string")))));
  define("error", 1, undefined, (args) => {
    throw new UserError(stringOf(args[0], "error"), args.slice(1).map(show));
  });
}
