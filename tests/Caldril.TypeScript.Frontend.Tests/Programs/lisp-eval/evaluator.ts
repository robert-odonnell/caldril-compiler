import { ArityError, MalformedFormError, TypeMismatchError } from "./errors.ts";
import { installPrimitives } from "./primitives.ts";
import { Reader } from "./reader.ts";
import { Environment, NIL, TRUE, describe, isTruthy, list, listItems, show, sym } from "./values.ts";
import type { Closure, Value } from "./values.ts";

/** One turn of the evaluator: a finished value, or an expression in tail position still to evaluate. */
type Step =
  | { readonly kind: "done"; readonly value: Value }
  | { readonly kind: "tail"; readonly expr: Value; readonly env: Environment };

function done(value: Value): Step {
  return { kind: "done", value };
}

function tail(expr: Value, env: Environment): Step {
  return { kind: "tail", expr, env };
}

export class Interpreter {
  readonly globals = new Environment();
  /** Expressions evaluated by the latest run. */
  steps = 0;
  /** The deepest nesting of the host's `evaluate` calls in the latest run. */
  maxDepth = 0;
  private depth = 0;

  constructor() {
    installPrimitives(this.globals);
  }

  /** Evaluates every form of the source in the global scope and returns the last value. */
  run(source: string): Value {
    this.steps = 0;
    this.maxDepth = 0;
    let result: Value = NIL;
    for (const form of new Reader(source).readAll()) {
      result = this.evaluate(form, this.globals);
    }
    return result;
  }

  /** A tail call does not recurse: the loop goes on with the callee's body, in constant host stack. */
  private evaluate(start: Value, startEnv: Environment): Value {
    this.depth += 1;
    this.maxDepth = Math.max(this.maxDepth, this.depth);
    try {
      let step = this.step(start, startEnv);
      while (step.kind === "tail") {
        step = this.step(step.expr, step.env);
      }
      return step.value;
    } finally {
      this.depth -= 1;
    }
  }

  private step(expr: Value, env: Environment): Step {
    this.steps += 1;
    if (expr.kind === "symbol") return done(env.lookup(expr.name));
    if (expr.kind !== "pair") return done(expr);
    const operands = listItems(expr.tail);
    if (operands === undefined) throw new MalformedFormError(show(expr), "a form must be a proper list");
    if (expr.head.kind === "symbol") {
      const special = this.specialForm(expr.head.name, operands, env);
      if (special !== undefined) return special;
    }
    const callee = this.evaluate(expr.head, env);
    const args = operands.map((operand) => this.evaluate(operand, env));
    if (callee.kind === "primitive") {
      if (args.length < callee.minArgs || (callee.maxArgs !== undefined && args.length > callee.maxArgs)) {
        const orMore = callee.maxArgs === undefined ? " or more" : "";
        throw new ArityError(callee.name, `${callee.minArgs}${orMore} argument(s)`, args.length);
      }
      return done(callee.invoke(args));
    }
    if (callee.kind !== "closure") throw new TypeMismatchError("call", "a procedure", describe(callee));
    if (args.length !== callee.params.length) {
      const name = callee.name === "" ? "lambda" : callee.name;
      throw new ArityError(name, `${callee.params.length} argument(s)`, args.length);
    }
    const scope = new Environment(callee.env);
    callee.params.forEach((param, index) => scope.define(param, args[index]));
    return this.sequence(callee.body, scope);
  }

  /** Evaluates all but the last expression; the last is in tail position. */
  private sequence(body: readonly Value[], env: Environment): Step {
    if (body.length === 0) return done(NIL);
    body.slice(0, -1).forEach((expr) => this.evaluate(expr, env));
    return tail(body[body.length - 1], env);
  }

  /** The step of a special form, or undefined when the name is an ordinary one. */
  private specialForm(name: string, operands: readonly Value[], env: Environment): Step | undefined {
    switch (name) {
      case "quote":
        if (operands.length !== 1) throw new MalformedFormError("quote", "takes exactly one datum");
        return done(operands[0]);
      case "if": {
        if (operands.length < 2 || operands.length > 3) throw new MalformedFormError("if", "takes a test and one or two branches");
        if (isTruthy(this.evaluate(operands[0], env))) return tail(operands[1], env);
        return operands.length === 3 ? tail(operands[2], env) : done(NIL);
      }
      case "cond":
        for (const clause of operands) {
          const parts = listItems(clause);
          if (parts === undefined || parts.length === 0) throw new MalformedFormError("cond", `bad clause ${show(clause)}`);
          const test = parts[0];
          const value = test.kind === "symbol" && test.name === "else" ? TRUE : this.evaluate(test, env);
          if (isTruthy(value)) return parts.length === 1 ? done(value) : this.sequence(parts.slice(1), env);
        }
        return done(NIL);
      case "define":
        return done(this.define(operands, env));
      case "set!": {
        const target = operands.at(0);
        if (operands.length !== 2 || target === undefined || target.kind !== "symbol") {
          throw new MalformedFormError("set!", "takes a symbol and a value");
        }
        env.assign(target.name, this.evaluate(operands[1], env));
        return done(NIL);
      }
      case "lambda":
        if (operands.length === 0) throw new MalformedFormError("lambda", "needs a parameter list");
        return done(this.closure("", operands[0], operands.slice(1), env));
      case "let": {
        const bindings = (operands.length >= 2 ? listItems(operands[0]) : undefined)?.map((binding) => listItems(binding) ?? []);
        if (bindings === undefined || bindings.some((parts) => parts.length !== 2)) {
          throw new MalformedFormError("let", "takes a list of (name value) bindings and a body");
        }
        // (let ((name value) ...) body ...) is ((lambda (name ...) body ...) value ...).
        const lambda = list([sym("lambda"), list(bindings.map((parts) => parts[0])), ...operands.slice(1)]);
        return tail(list([lambda, ...bindings.map((parts) => parts[1])]), env);
      }
      case "begin":
        return this.sequence(operands, env);
      default:
        return undefined;
    }
  }

  private closure(name: string, parameters: Value, body: readonly Value[], env: Environment): Closure {
    const items = listItems(parameters);
    if (items === undefined) throw new MalformedFormError("lambda", `parameters ${show(parameters)} are not a list`);
    const params: string[] = [];
    for (const item of items) {
      if (item.kind !== "symbol") throw new MalformedFormError("lambda", `parameter ${show(item)} is not a symbol`);
      params.push(item.name);
    }
    if (body.length === 0) throw new MalformedFormError("lambda", "has no body");
    return { kind: "closure", name, params, body, env };
  }

  /** (define name value) or (define (name parameter ...) body ...); the value is the name. */
  private define(operands: readonly Value[], env: Environment): Value {
    const target = operands.at(0);
    if (target !== undefined && target.kind === "pair" && target.head.kind === "symbol") {
      const name = target.head.name;
      env.define(name, this.closure(name, target.tail, operands.slice(1), env));
      return sym(name);
    }
    if (target === undefined || target.kind !== "symbol" || operands.length !== 2) {
      throw new MalformedFormError("define", "takes a name and a value, or a (name parameter ...) and a body");
    }
    const value = this.evaluate(operands[1], env);
    env.define(target.name, value.kind === "closure" && value.name === "" ? { ...value, name: target.name } : value);
    return sym(target.name);
  }
}
