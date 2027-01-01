import type { Expr } from "./parser.ts";

export class EvaluationError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "EvaluationError";
  }
}

export type Builtin = (args: readonly number[]) => number;

export class Scope {
  private readonly variables = new Map<string, number>();
  private readonly functions = new Map<string, { arity: number; apply: Builtin }>();

  define(name: string, value: number): this {
    this.variables.set(name, value);
    return this;
  }

  register(name: string, arity: number, apply: Builtin): this {
    this.functions.set(name, { arity, apply });
    return this;
  }

  lookup(name: string): number {
    const value = this.variables.get(name);
    if (value === undefined) {
      throw new EvaluationError("unknown variable " + name);
    }
    return value;
  }

  call(name: string, args: readonly number[]): number {
    const fn = this.functions.get(name);
    if (fn === undefined) {
      throw new EvaluationError("unknown function " + name);
    }
    if (fn.arity >= 0 && fn.arity !== args.length) {
      throw new EvaluationError(
        name + " takes " + String(fn.arity) + " argument" + (fn.arity === 1 ? "" : "s") + ", got " + String(args.length),
      );
    }
    return fn.apply(args);
  }
}

function factorial(n: number): number {
  if (!Number.isInteger(n) || n < 0) {
    throw new EvaluationError("factorial needs a non-negative integer");
  }
  let product = 1;
  for (let i = 2; i <= n; i++) {
    product *= i;
  }
  return product;
}

function integerPower(base: number, exponent: number): number {
  if (!Number.isInteger(exponent) || exponent < 0) {
    throw new EvaluationError("the exponent must be a non-negative integer");
  }
  let result = 1;
  let factor = base;
  let remaining = exponent;
  while (remaining > 0) {
    if (remaining % 2 === 1) {
      result *= factor;
    }
    factor *= factor;
    remaining = Math.floor(remaining / 2);
  }
  return result;
}

function truth(value: boolean): number {
  return value ? 1 : 0;
}

export function evaluate(expr: Expr, scope: Scope): number {
  switch (expr.kind) {
    case "number":
      return expr.value;
    case "variable":
      return scope.lookup(expr.name);
    case "unary": {
      const operand = evaluate(expr.operand, scope);
      if (expr.op === "-") {
        return 0 - operand;
      }
      if (expr.op === "!") {
        return truth(operand === 0);
      }
      return operand;
    }
    case "postfix":
      return factorial(evaluate(expr.operand, scope));
    case "conditional":
      return evaluate(expr.test, scope) !== 0 ? evaluate(expr.then, scope) : evaluate(expr.otherwise, scope);
    case "call":
      return scope.call(
        expr.name,
        expr.args.map((arg) => evaluate(arg, scope)),
      );
    case "binary": {
      if (expr.op === "&&") {
        return truth(evaluate(expr.left, scope) !== 0 && evaluate(expr.right, scope) !== 0);
      }
      if (expr.op === "||") {
        return truth(evaluate(expr.left, scope) !== 0 || evaluate(expr.right, scope) !== 0);
      }
      const left = evaluate(expr.left, scope);
      const right = evaluate(expr.right, scope);
      switch (expr.op) {
        case "+":
          return left + right;
        case "-":
          return left - right;
        case "*":
          return left * right;
        case "/":
          if (right === 0) {
            throw new EvaluationError("division by zero at column " + String(expr.column));
          }
          return left / right;
        case "%":
          if (right === 0) {
            throw new EvaluationError("division by zero at column " + String(expr.column));
          }
          return left % right;
        case "^":
          return integerPower(left, right);
        case "<":
          return truth(left < right);
        case "<=":
          return truth(left <= right);
        case ">":
          return truth(left > right);
        case ">=":
          return truth(left >= right);
        case "==":
          return truth(left === right);
        case "!=":
          return truth(left !== right);
        default:
          throw new EvaluationError("unknown operator " + expr.op);
      }
    }
  }
}
