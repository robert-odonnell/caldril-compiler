export type Expr =
  | { kind: "num"; value: number }
  | { kind: "var"; name: string }
  | { kind: "neg"; operand: Expr }
  | { kind: "bin"; op: string; left: Expr; right: Expr }
  | { kind: "call"; fn: string; args: Expr[] };

export function show(e: Expr): string {
  switch (e.kind) {
    case "num":
      return String(e.value);
    case "var":
      return e.name;
    case "neg":
      return `(-${show(e.operand)})`;
    case "bin":
      return `(${show(e.left)} ${e.op} ${show(e.right)})`;
    case "call":
      return `${e.fn}(${e.args.map(show).join(", ")})`;
  }
}

export function evaluate(e: Expr, env: Map<string, number>): number {
  switch (e.kind) {
    case "num":
      return e.value;
    case "var": {
      const value = env.get(e.name);
      if (value === undefined) {
        throw new Error(`unknown variable '${e.name}'`);
      }
      return value;
    }
    case "neg":
      return -evaluate(e.operand, env);
    case "bin": {
      const l = evaluate(e.left, env);
      const r = evaluate(e.right, env);
      switch (e.op) {
        case "+":
          return l + r;
        case "-":
          return l - r;
        case "*":
          return l * r;
        case "/":
          if (r === 0) {
            throw new Error("division by zero");
          }
          return l / r;
        case "%":
          return l % r;
        case "^":
          return Math.pow(l, r);
        default:
          throw new Error(`unknown operator '${e.op}'`);
      }
    }
    case "call": {
      const args = e.args.map((a) => evaluate(a, env));
      switch (e.fn) {
        case "max":
          return Math.max(...args);
        case "min":
          return Math.min(...args);
        case "sqrt":
          return Math.sqrt(args[0]);
        case "abs":
          return Math.abs(args[0]);
        default:
          throw new Error(`unknown function '${e.fn}'`);
      }
    }
  }
}

export function countNodes(e: Expr): number {
  switch (e.kind) {
    case "num":
    case "var":
      return 1;
    case "neg":
      return 1 + countNodes(e.operand);
    case "bin":
      return 1 + countNodes(e.left) + countNodes(e.right);
    case "call":
      return e.args.reduce((sum, arg) => sum + countNodes(arg), 1);
  }
}
