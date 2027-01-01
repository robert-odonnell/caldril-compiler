import { add, call, div, intPow, key, mul, neg, num, pow, unreachable } from "./expr.ts";
import type { Expr } from "./expr.ts";

export interface Simplified {
  readonly expr: Expr;
  readonly passes: number;
}

function gcd(a: number, b: number): number {
  return b === 0 ? Math.abs(a) : gcd(b, a % b);
}

/** Splits `c * rest` into its numeric coefficient and the rest, absent for a plain number. */
function split(e: Expr): [number, Expr | undefined] {
  if (e.kind === "num") {
    return [e.value, undefined];
  }
  if (e.kind === "neg") {
    const [coefficient, rest] = split(e.inner);
    return [-coefficient, rest];
  }
  return e.kind === "mul" && e.left.kind === "num" ? [e.left.value, e.right] : [1, e];
}

/** The inverse of `split`, in the one form the rules keep: c*rest, -rest, rest or a number. */
function scaled(coefficient: number, rest: Expr | undefined): Expr {
  if (rest === undefined || coefficient === 0) {
    return num(coefficient);
  }
  if (coefficient === 1) {
    return rest;
  }
  return coefficient === -1 ? neg(rest) : mul(num(coefficient), rest);
}

function asPower(e: Expr): [Expr, number] {
  return e.kind === "pow" ? [e.base, e.exponent] : [e, 1];
}

/** Adds up the numbers attached to structurally equal expressions, in first-seen order. */
function collect(pairs: readonly [Expr, number][]): [Expr, number][] {
  const slots = new Map<string, number>();
  const collected: [Expr, number][] = [];
  for (const [e, amount] of pairs) {
    const id = key(e);
    const slot = slots.get(id);
    if (slot === undefined) {
      slots.set(id, collected.length);
      collected.push([e, amount]);
    } else {
      collected[slot] = [e, collected[slot][1] + amount];
    }
  }
  return collected;
}

/** The terms of a sum with their coefficients. Returns the sum of its plain numbers. */
function flattenSum(e: Expr, terms: [Expr, number][]): number {
  if (e.kind === "add") {
    const left = flattenSum(e.left, terms);
    return left + flattenSum(e.right, terms);
  }
  const [coefficient, rest] = split(e);
  if (rest === undefined) {
    return coefficient;
  }
  terms.push([rest, coefficient]);
  return 0;
}

/** Collects like terms: a + 2*a becomes 3*a, and the numbers are added up and go last. */
function sumRule(e: Expr): Expr {
  const terms: [Expr, number][] = [];
  const constant = flattenSum(e, terms);
  let sum: Expr | undefined;
  for (const [rest, coefficient] of collect(terms)) {
    if (coefficient !== 0) {
      const term = scaled(coefficient, rest);
      sum = sum === undefined ? term : add(sum, term);
    }
  }
  if (sum === undefined) {
    return num(constant);
  }
  return constant === 0 ? sum : add(sum, num(constant));
}

/** The factors of a product as powers. Returns the product of its numbers and signs. */
function flattenProduct(e: Expr, factors: [Expr, number][]): number {
  if (e.kind === "mul") {
    const left = flattenProduct(e.left, factors);
    return left * flattenProduct(e.right, factors);
  }
  if (e.kind === "neg") {
    return -flattenProduct(e.inner, factors);
  }
  if (e.kind === "num") {
    return e.value;
  }
  factors.push(asPower(e));
  return 1;
}

/** Folds the numbers of a product into one coefficient and equal bases into one power. */
function productRule(e: Expr): Expr {
  const factors: [Expr, number][] = [];
  const coefficient = flattenProduct(e, factors);
  let product: Expr | undefined;
  for (const [base, exponent] of collect(factors)) {
    if (exponent !== 0) {
      const factor = exponent === 1 ? base : pow(base, exponent);
      product = product === undefined ? factor : mul(product, factor);
    }
  }
  return scaled(coefficient, product);
}

/** Reduces the numeric fraction and cancels powers of a base that both sides share. */
function quotientRule(e: Expr, top: Expr, bottom: Expr): Expr {
  let [above, numerator] = split(top);
  let [below, denominator] = split(bottom);
  if (below === 0) {
    return e;
  }
  if (above === 0) {
    return num(0);
  }
  const common = gcd(above, below) * Math.sign(below);
  above /= common;
  below /= common;
  if (numerator !== undefined && denominator !== undefined) {
    const [base, upper] = asPower(numerator);
    const [lowerBase, lower] = asPower(denominator);
    if (key(base) === key(lowerBase)) {
      numerator = upper > lower ? productRule(pow(base, upper - lower)) : undefined;
      denominator = lower > upper ? productRule(pow(base, lower - upper)) : undefined;
    }
  }
  if (denominator === undefined && below === 1) {
    return scaled(above, numerator);
  }
  return div(scaled(above, numerator), scaled(below, denominator));
}

function powerRule(e: Expr, base: Expr, exponent: number): Expr {
  if (exponent <= 1) {
    return exponent === 0 ? num(1) : base;
  }
  switch (base.kind) {
    case "num":
      return num(intPow(base.value, exponent));
    case "pow":
      return pow(base.base, base.exponent * exponent);
    case "mul":
      return mul(pow(base.left, exponent), pow(base.right, exponent));
    case "neg":
      return mul(num(intPow(-1, exponent)), pow(base.inner, exponent));
    default:
      return e;
  }
}

/** Applies the rule for the node's own kind. Its operands are already simplified. */
function rewrite(e: Expr): Expr {
  switch (e.kind) {
    case "num":
    case "var":
      return e;
    case "add":
      return sumRule(e);
    case "mul":
    case "neg":
      return productRule(e);
    case "div":
      return quotientRule(e, e.left, e.right);
    case "pow":
      return powerRule(e, e.base, e.exponent);
    case "call":
      if (e.arg.kind === "num" && e.arg.value === 0 && e.fn !== "ln") {
        return num(e.fn === "sin" ? 0 : 1);
      }
      return e.fn === "ln" && e.arg.kind === "call" && e.arg.fn === "exp" ? e.arg.arg : e;
    default:
      return unreachable(e);
  }
}

function mapOperands(e: Expr, each: (operand: Expr) => Expr): Expr {
  switch (e.kind) {
    case "num":
    case "var":
      return e;
    case "add":
      return add(each(e.left), each(e.right));
    case "mul":
      return mul(each(e.left), each(e.right));
    case "div":
      return div(each(e.left), each(e.right));
    case "neg":
      return neg(each(e.inner));
    case "pow":
      return pow(each(e.base), e.exponent);
    case "call":
      return call(e.fn, each(e.arg));
    default:
      return unreachable(e);
  }
}

/** Sweeps the tree, operands before the node that holds them, until a sweep changes nothing. */
export function simplify(e: Expr): Simplified {
  const sweep = (node: Expr): Expr => rewrite(mapOperands(node, sweep));
  let current = e;
  for (let passes = 1; ; passes++) {
    const next = sweep(current);
    if (key(next) === key(current)) {
      return { expr: current, passes };
    }
    current = next;
  }
}
