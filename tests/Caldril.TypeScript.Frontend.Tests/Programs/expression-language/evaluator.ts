import type { BinaryOperator, Expression, Statement } from "Syntax/ast.ts";
import type { Span } from "Syntax/tokens.ts";

export type Value = number | string | boolean;
type Native = (...args: Value[]) => Value;
type Callable = Native | { parameters: readonly string[]; body: Expression };

export class EvaluationError extends Error {
  constructor(message: string, readonly span: Span) {
    super(message);
    this.name = "EvaluationError";
  }
}

const arithmetic = {
  "-": (a, b) => a - b,
  "*": (a, b) => a * b,
  "/": (a, b) => a / b,
  "^": (a, b) => a ** b,
  "<": (a, b) => a < b,
  ">": (a, b) => a > b,
} satisfies Partial<Record<BinaryOperator, (a: number, b: number) => Value>>;

export class Environment {
  private readonly values: Map<string, Value>;
  private readonly functions = new Map<string, Callable>([
    ["max", (...args) => Math.max(...args.map(Number))],
    ["len", text => String(text).length],
    ["upper", text => String(text).toUpperCase()],
  ]);

  constructor(values: Readonly<Record<string, Value>> = {}) {
    this.values = new Map(Object.entries(values));
  }

  run(statement: Statement): Value | undefined {
    switch (statement.kind) {
      case "assignment":
        this.values.set(statement.name, this.evaluate(statement.value));
        return undefined;
      case "function": {
        const { name, parameters, body } = statement;
        this.functions.set(name, { parameters, body });
        return;
      }
      case "expression":
        return this.evaluate(statement.value);
    }
  }

  private evaluate(node: Expression, locals: ReadonlyMap<string, Value> = this.values): Value {
    const go = (inner: Expression) => this.evaluate(inner, locals);
    switch (node.kind) {
      case "literal":
        return node.value;
      case "name": {
        const value = locals.get(node.name) ?? this.values.get(node.name);
        if (value === undefined) throw new EvaluationError(`'${node.name}' is not defined`, node);
        return value;
      }
      case "negate":
        return -this.number(go(node.operand), node.operand);
      case "binary": {
        const { operator } = node;
        const [left, right] = [go(node.left), go(node.right)];
        if (operator === "==") return left === right;
        if (operator === "+") return typeof left === "number" && typeof right === "number" ? left + right : `${left}${right}`;
        return arithmetic[operator](this.number(left, node.left), this.number(right, node.right));
      }
      case "conditional": {
        const test = go(node.test);
        return test !== "" && test !== 0 && test === test && test !== false ? go(node.then) : go(node.otherwise);
      }
      case "call": {
        const callee = this.functions.get(node.callee);
        if (!callee) throw new EvaluationError(`'${node.callee}' is not a function`, node);
        const args: Value[] = [];
        for (const argument of node.args) args.push(go(argument));
        if (typeof callee === "function") return callee(...args);
        if (args.length !== callee.parameters.length) throw new EvaluationError(`'${node.callee}' takes ${callee.parameters.length} arguments, not ${args.length}`, node);
        const bindings = new Map<string, Value>();
        for (const [i, name] of callee.parameters.entries()) {
          const value = args.at(i);
          if (value === undefined) throw new EvaluationError("missing argument", node);
          bindings.set(name, value);
        }
        return this.evaluate(callee.body, bindings);
      }
      case "error":
        throw new EvaluationError("the program has errors", node);
    }
  }

  private number(value: Value, { start, end }: Span): number {
    if (typeof value !== "number") throw new EvaluationError(`expected a number, got ${typeof value}`, { start, end });
    return value;
  }
}
