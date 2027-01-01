import { EvaluationError, centralDifference, differentiate, evaluate } from "./calculus.ts";
import type { Expr } from "./expr.ts";
import { ExprSyntaxError, parseExpr } from "./parser.ts";
import { show } from "./printer.ts";
import { simplify } from "./simplify.ts";

/** Fixed decimals, with a value that rounds to zero printed without a sign. */
function fixed(value: number, digits: number): string {
  let scale = 1;
  for (let i = 0; i < digits; i++) {
    scale *= 10;
  }
  return Math.round(Math.abs(value) * scale) === 0 ? (0).toFixed(digits) : value.toFixed(digits);
}

function point(values: ReadonlyMap<string, number>): string {
  return Array.from(values, ([name, value]) => `${name}=${value}`).join(", ");
}

let checked = 0;
let agreed = 0;
let reparsed = 0;

/** Differentiates, simplifies, and compares the result with a central difference at the point. */
function derive(e: Expr, by: string, values: ReadonlyMap<string, number>): void {
  const raw = differentiate(e, by);
  const tidy = simplify(raw);
  const text = show(tidy.expr);
  console.log(`  d/d${by} = ${text}   [${show(raw).length} -> ${text.length} characters, ${tidy.passes} passes]`);
  const exact = evaluate(tidy.expr, values);
  const numeric = centralDifference(e, by, values, 0.00001);
  const close = Math.abs(exact - numeric) < 0.000001;
  console.log(`    at ${point(values)}: ${fixed(exact, 5)}, central difference ${fixed(numeric, 5)}, ${close ? "agree" : "DIFFER"}`);
  checked++;
  agreed += close ? 1 : 0;
  reparsed += show(simplify(parseExpr(text)).expr) === text ? 1 : 0;
}

function study(source: string, at: readonly [string, number][]): void {
  const values = new Map<string, number>(at);
  const parsed = parseExpr(source);
  const tidy = simplify(parsed).expr;
  const shown = show(parsed);
  const same = show(tidy) === shown;
  console.log(`f = ${shown}${same ? "" : "  =>  " + show(tidy)}   f(${point(values)}) = ${fixed(evaluate(tidy, values), 5)}`);
  for (const [by] of at) {
    derive(parsed, by, values);
  }
}

/** Runs one case and prints its result or the error it was refused with. */
function attempt(label: string, action: () => string): void {
  try {
    console.log(`  ${label}: ${action()}`);
  } catch (error) {
    if (error instanceof ExprSyntaxError) {
      console.log(`  ${label}: offset ${error.offset}: ${error.message}`);
    } else if (error instanceof EvaluationError) {
      console.log(`  ${label}: ${error.fault} (${error.message})`);
    } else {
      throw error;
    }
  }
}

study("x^3 + 2*x^2 - 5*x + 7", [["x", 2]]);
study("(x + 1)*(x + 1)", [["x", 1.5]]);
study("x*x + 2*x*x - (3 - 3) + 0*x", [["x", -2]]);
study("sin(x)*cos(x)", [["x", 0.5]]);
study("exp(2*x)/x", [["x", 1.25]]);
study("ln(x^2 + 1)", [["x", 3]]);
study("sin(x^2)^3", [["x", 0.75]]);
study("exp(-x^2/2)", [["x", 1]]);
study("(x^2 - 1)/(x + 1)", [["x", 2]]);
study("(2*x)^3/(4*x)", [["x", 3]]);
study("x^2*y + y^3 - 4*x*y", [["x", 3], ["y", -2]]);

console.log("higher derivatives of x^4 - 3*x^2 and of sin(x):");
let quartic = parseExpr("x^4 - 3*x^2");
let sine = parseExpr("sin(x)");
for (let order = 1; order <= 5; order++) {
  quartic = simplify(differentiate(quartic, "x")).expr;
  sine = simplify(differentiate(sine, "x")).expr;
  console.log(`  order ${order}: ${show(quartic)} and ${show(sine)}`);
}
console.log(`checks: ${agreed} of ${checked} derivatives agree with the central difference, ${reparsed} print and re-read unchanged`);

console.log("syntax errors:");
for (const source of ["2*(x + 1", "x^y", "x^-2", "tan(x)", "3 + * 4", "x $ 2", "2x", "1.5*x", ""]) {
  attempt(`"${source}"`, () => show(parseExpr(source)));
}

console.log("evaluation errors:");
const failing: readonly [string, number][] = [["1/(x - 2)", 2], ["ln(x - 3)", 1], ["x*y", 1], ["x/(x - x)", 5], ["ln(exp(x))", 5]];
for (const [source, x] of failing) {
  const values = new Map<string, number>([["x", x]]);
  attempt(`${source} at x=${x}`, () => fixed(evaluate(simplify(parseExpr(source)).expr, values), 5));
}
