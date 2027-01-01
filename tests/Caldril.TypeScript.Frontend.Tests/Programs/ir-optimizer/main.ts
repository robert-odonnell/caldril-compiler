import { Cfg } from "./cfg.ts";
import { IrRuntimeError, execute } from "./interp.ts";
import { IrError } from "./ir.ts";
import type { Func } from "./ir.ts";
import { parseFunc } from "./parser.ts";
import { Optimizer } from "./passes.ts";

function run(func: Func, args: readonly number[]): [string, number] {
  try {
    const [result, steps] = execute(func, args, 400);
    return [String(result), steps];
  } catch (error) {
    if (error instanceof IrRuntimeError) {
      return [`${error.message} in ${error.block}`, 0];
    }
    throw error;
  }
}

function study(source: string, inputs: readonly number[][]): void {
  const original = parseFunc(source);
  const optimized = parseFunc(source);
  console.log(`${original.name}: ${original.blocks.size} blocks, ${original.size} instructions`);
  original.listing().slice(1).forEach((line) => console.log(line));
  const dominated = Array.from(new Cfg(original).dominators(), ([label, by]) => `${label}{${[...by].filter((name) => name !== label).join(" ")}}`);
  console.log(`  strict dominators: ${dominated.slice(1).join(" ")}`);
  new Optimizer(optimized).run().forEach((round, index) => {
    console.log(`  round ${index + 1}: ${round.constants} constants, ${round.folded} folded, ${round.branches} branches, ` +
      `${round.copies} copies, ${round.dead} dead, ${round.blocks} blocks removed`);
  });
  const text = optimized.listing().join("\n");
  const stable = parseFunc(text).listing().join("\n") === text;
  console.log(`  optimized: ${optimized.blocks.size} blocks, ${optimized.size} instructions, reads back ${stable ? "unchanged" : "CHANGED"}`);
  if (optimized.size < original.size) {
    optimized.listing().slice(1).forEach((line) => console.log(line));
  }
  for (const args of inputs) {
    const [before, stepsBefore] = run(original, args);
    const [after, stepsAfter] = run(optimized, args);
    const steps = stepsBefore === 0 ? "" : `, ${stepsBefore} -> ${stepsAfter} steps`;
    console.log(`  ${original.name}(${args.join(", ")}) = ${before}; ${before === after ? "same optimized" + steps : "MISMATCH: " + after}`);
  }
}

study([
  "func pick(n)",
  "entry: a = 4; b = a * 3; c = b - 2; big = 20 < c; br big, large, small",
  "large: k = 100; r = n * k; goto join",
  "small: k = 2; t = n + c; u = t; r = u * k; goto join",
  "join: s = r + k; ret s",
].join("\n"), [[0], [7], [-12]]);

study([
  "func weighted(n)   # the sum of i * scale for i in 0..n, then its mean",
  "entry: scale = 2 * 3; debug = scale < 5; stop = n + 1; i = 0; sum = 0; goto head",
  "head: more = i < stop; br more, body, exit",
  "body: term = i * scale; br debug, trace, step",
  "trace: sum = sum + 1000; goto step",
  "step: sum = sum + term; old = i; i = old + 1; goto head",
  "exit: mean = sum / n; spare = sum % n; half = sum / 2; ret mean",
].join("\n"), [[5], [1], [0]]);

study([
  "func gcd(a, b)",
  "head: stop = b == 0; br stop, done, step",
  "step: r = a % b; a = b; b = r; goto head",
  "done: ret a",
].join("\n"), [[1071, 462], [17, 5], [0, 9]]);

console.log("rejected sources:");
const rejected: readonly string[] = [
  "entry: ret 0",
  "func f(x)\nentry: y = x +; ret y",
  "func f(x)\nentry: y = x ^ 2; ret y",
  "func f(x)\nentry: ret x\nentry: ret 0",
  "func f(x)\nentry: br x, yes, no\nyes: ret 1",
  "func f(x)\nentry: y = x\nnext: ret y",
  "func f(x)\nentry: ret x; x = 1",
  "func f(x)\nentry: goto",
];
for (const source of rejected) {
  try {
    console.log(`  ${source.split("\n").join(" | ")}: accepted with ${parseFunc(source).size} instructions`);
  } catch (error) {
    if (error instanceof IrError) {
      console.log(`  ${source.split("\n").join(" | ")}: ${error.line}:${error.column} ${error.message}`);
    } else {
      throw error;
    }
  }
}

console.log("runtime errors:");
const spin = parseFunc("func spin(n)\nloop: n = n + 1; goto loop");
const early = parseFunc("func early(n)\nentry: br n, set, use\nset: x = 1; goto use\nuse: ret x");
console.log(`  spin(0): ${run(spin, [0])[0]}; spin(): ${run(spin, [])[0]}`);
console.log(`  early(1) = ${run(early, [1])[0]}; early(0): ${run(early, [0])[0]}`);
