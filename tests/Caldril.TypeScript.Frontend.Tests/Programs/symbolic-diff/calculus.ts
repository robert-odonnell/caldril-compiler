import { add, call, div, intPow, mul, neg, num, pow, unreachable } from "./expr.ts";
import type { Expr } from "./expr.ts";

export class EvaluationError extends Error {
  readonly fault: string;

  constructor(fault: string, detail: string) {
    super(detail);
    this.name = "EvaluationError";
    this.fault = fault;
  }
}

function fail(fault: string, detail: string): never {
  throw new EvaluationError(fault, detail);
}

/** The derivative with respect to one variable, by the textbook rules and with no tidying. */
export function differentiate(e: Expr, by: string): Expr {
  switch (e.kind) {
    case "num":
      return num(0);
    case "var":
      return num(e.name === by ? 1 : 0);
    case "add":
      return add(differentiate(e.left, by), differentiate(e.right, by));
    case "mul":
      return add(mul(differentiate(e.left, by), e.right), mul(e.left, differentiate(e.right, by)));
    case "div": {
      const top = add(mul(differentiate(e.left, by), e.right), neg(mul(e.left, differentiate(e.right, by))));
      return div(top, pow(e.right, 2));
    }
    case "neg":
      return neg(differentiate(e.inner, by));
    case "pow":
      return mul(mul(num(e.exponent), pow(e.base, e.exponent - 1)), differentiate(e.base, by));
    case "call": {
      const inner = differentiate(e.arg, by);
      switch (e.fn) {
        case "sin":
          return mul(call("cos", e.arg), inner);
        case "cos":
          return mul(neg(call("sin", e.arg)), inner);
        case "exp":
          return mul(e, inner);
        case "ln":
          return div(inner, e.arg);
        default:
          return unreachable(e.fn);
      }
    }
    default:
      return unreachable(e);
  }
}

export function evaluate(e: Expr, values: ReadonlyMap<string, number>): number {
  switch (e.kind) {
    case "num":
      return e.value;
    case "var":
      return values.get(e.name) ?? fail("unbound variable", e.name);
    case "add":
      return evaluate(e.left, values) + evaluate(e.right, values);
    case "mul":
      return evaluate(e.left, values) * evaluate(e.right, values);
    case "div": {
      const bottom = evaluate(e.right, values);
      return bottom === 0 ? fail("division by zero", "the divisor is 0") : evaluate(e.left, values) / bottom;
    }
    case "neg":
      return -evaluate(e.inner, values);
    case "pow":
      return intPow(evaluate(e.base, values), e.exponent);
    case "call": {
      const arg = evaluate(e.arg, values);
      switch (e.fn) {
        case "sin":
          return Math.sin(arg);
        case "cos":
          return Math.cos(arg);
        case "exp":
          return Math.exp(arg);
        case "ln":
          return arg > 0 ? Math.log(arg) : fail("logarithm of a non-positive number", `ln(${arg})`);
        default:
          return unreachable(e.fn);
      }
    }
    default:
      return unreachable(e);
  }
}

/** The slope from two nearby samples, to check a symbolic derivative against. */
export function centralDifference(e: Expr, by: string, values: ReadonlyMap<string, number>, h: number): number {
  const at = values.get(by) ?? 0;
  const above = new Map<string, number>(values);
  const below = new Map<string, number>(values);
  above.set(by, at + h);
  below.set(by, at - h);
  return (evaluate(e, above) - evaluate(e, below)) / (2 * h);
}
