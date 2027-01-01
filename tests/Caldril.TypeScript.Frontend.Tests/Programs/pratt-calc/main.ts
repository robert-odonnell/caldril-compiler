import { EvaluationError, evaluate, Scope } from "./evaluate.ts";
import { SyntaxError2 } from "./lexer.ts";
import { countNodes, Parser, toPrefixForm } from "./parser.ts";

const scope = new Scope()
  .define("x", 3)
  .define("y", 4)
  .define("rate", 0.25)
  .register("max", -1, (args) => args.reduce((a, b) => (b > a ? b : a)))
  .register("min", -1, (args) => args.reduce((a, b) => (b < a ? b : a)))
  .register("abs", 1, (args) => Math.abs(args[0]))
  .register("sqrt", 1, (args) => Math.sqrt(args[0]))
  .register("clamp", 3, (args) => Math.min(Math.max(args[0], args[1]), args[2]));

function show(source: string): void {
  try {
    const tree = new Parser(source).parse();
    const value = evaluate(tree, scope);
    console.log(source + "  =>  " + toPrefixForm(tree) + "  =  " + String(value));
  } catch (error) {
    if (error instanceof SyntaxError2) {
      console.log(source);
      console.log(" ".repeat(error.column - 1) + "^ " + error.message);
    } else if (error instanceof EvaluationError) {
      console.log(source + "  =>  error: " + error.message);
    } else {
      throw error;
    }
  }
}

console.log("-- precedence and associativity");
show("1 + 2 * 3");
show("(1 + 2) * 3");
show("10 - 4 - 3");
show("2 ^ 3 ^ 2");
show("-2 ^ 2");
show("2 * -x");
show("3! + 4!");
show("-3!");
show("2 ^ 3!");
show("18 / 3 / 2 % 2");

console.log("-- comparisons, logic and conditionals");
show("x < y && y < 5");
show("x == 3 || 1 / 0");
show("!(x > y) != 0");
show("x > y ? x : y");
show("x > 1 ? y > 1 ? 11 : 10 : 0");
show("x > 9 ? 1 : y > 9 ? 2 : 3");
show("1 + (x >= 3 ? 10 : 20) * 2");

console.log("-- functions");
show("max(x, y, 2) + min(x, y, 2)");
show("sqrt(x * x + y * y)");
show("clamp(x * rate * 10, 0, 5)");
show("abs(-max(1, 2))");
show("max(1)");

console.log("-- errors");
show("1 + * 2");
show("(1 + 2");
show("max(1, 2");
show("1 2");
show("3 $ 4");
show("1.2.3");
show("x = 3");
show("x ? 1");
show("");
show("4 / (x - 3)");
show("zeta + 1");
show("sqrt(1, 2)");
show("cube(2)");
show("2 ^ 0.5");
show("(0 - 1)!");

const sizes = ["1", "1 + 2 * 3", "max(x, y, 2) + min(x, y, 2)", "x > 1 ? y > 1 ? 11 : 10 : 0"];
console.log("nodes: " + sizes.map((s) => String(countNodes(new Parser(s).parse()))).join(", "));
