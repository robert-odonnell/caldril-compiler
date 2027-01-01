import { Parser } from "./parser.ts";
import { evaluate, show, countNodes } from "./ast.ts";
import { ParseError } from "./tokens.ts";

const env = new Map<string, number>();
env.set("x", 3);
env.set("y", 4);
env.set("rate", 0.25);

const inputs = [
  "1 + 2 * 3",
  "(1 + 2) * 3",
  "2 ^ 3 ^ 2",
  "-x + y * 2",
  "max(x, y, 10) / 4",
  "sqrt(x * x + y * y)",
  "10 % 4 - 7 / 2",
  "rate * (100 - abs(-20))",
  "min(2, 1.5) * 1.1",
  "1 / 0",
  "2 * (3 + )",
  "z + 1",
  "3 $ 4",
  "1.2.3 + 1",
  "max(1, 2",
];

let ok = 0;
let failed = 0;
for (const input of inputs) {
  const label = input.padEnd(24);
  try {
    const expr = new Parser(input).parse();
    const value = evaluate(expr, env);
    console.log(`${label} ${show(expr)} = ${value} [${countNodes(expr)} nodes]`);
    ok++;
  } catch (e) {
    failed++;
    if (e instanceof ParseError) {
      console.log(`${label} parse error at ${e.position}: ${e.message}`);
    } else if (e instanceof Error) {
      console.log(`${label} error: ${e.message}`);
    } else {
      throw e;
    }
  }
}
console.log(`${ok} evaluated, ${failed} failed`);
