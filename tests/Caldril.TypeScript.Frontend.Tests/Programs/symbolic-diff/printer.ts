import { div, mul, num, unreachable } from "./expr.ts";
import type { Expr } from "./expr.ts";

/** How tightly a node binds: sums 1, products, quotients and negations 2, powers 3, atoms 4. */
function precedence(e: Expr): number {
  if (e.kind === "add") {
    return 1;
  }
  if (e.kind === "mul" || e.kind === "div" || e.kind === "neg" || (e.kind === "num" && e.value < 0)) {
    return 2;
  }
  return e.kind === "pow" ? 3 : 4;
}

/** Splits off a leading minus sign, so that a sum can print `a - b` for `a + (-b)`. */
function splitSign(e: Expr): [boolean, Expr] {
  if (e.kind === "num" && e.value < 0) {
    return [true, num(-e.value)];
  }
  if (e.kind === "neg") {
    return [true, e.inner];
  }
  if (e.kind === "mul" || e.kind === "div") {
    const [negative, left] = splitSign(e.left);
    if (negative) {
      return [true, e.kind === "div" ? div(left, e.right) : mul(left, e.right)];
    }
  }
  return [false, e];
}

function startsWithMinus(e: Expr): boolean {
  if (e.kind === "add" || e.kind === "mul" || e.kind === "div") {
    return startsWithMinus(e.left);
  }
  return e.kind === "neg" || (e.kind === "num" && e.value < 0);
}

/** The operand's text, in parentheses when it binds more loosely than its place requires. */
function operand(e: Expr, minimum: number, leading: boolean): string {
  const text = show(e);
  return precedence(e) < minimum || (!leading && startsWithMinus(e)) ? `(${text})` : text;
}

/** Infix text with only the parentheses the grammar needs to read the same value back. */
export function show(e: Expr): string {
  switch (e.kind) {
    case "num":
      return String(e.value);
    case "var":
      return e.name;
    case "add": {
      const [negative, magnitude] = splitSign(e.right);
      if (negative) {
        return `${operand(e.left, 1, true)} - ${operand(magnitude, 2, false)}`;
      }
      return `${operand(e.left, 1, true)} + ${operand(e.right, 1, false)}`;
    }
    case "mul":
      return `${operand(e.left, 2, true)}*${operand(e.right, 2, false)}`;
    case "div":
      return `${operand(e.left, 2, true)}/${operand(e.right, 3, false)}`;
    case "neg":
      return `-${operand(e.inner, 2, false)}`;
    case "pow":
      return `${operand(e.base, 4, false)}^${e.exponent}`;
    case "call":
      return `${e.fn}(${show(e.arg)})`;
    default:
      return unreachable(e);
  }
}
