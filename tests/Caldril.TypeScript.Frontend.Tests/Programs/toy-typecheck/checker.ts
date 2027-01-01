import type { Term } from "./syntax.ts";
import { render } from "./syntax.ts";
import { assignable, BOOL, fn, INT, listOf, record, sameType, show, TEXT } from "./types.ts";
import type { Type } from "./types.ts";

export class TypeError2 extends Error {
  readonly term: string;

  constructor(term: Term, message: string) {
    super(message);
    this.name = "TypeError";
    this.term = render(term);
  }
}

export class Environment {
  private readonly bindings: Map<string, Type>;
  private readonly parent: Environment | undefined;

  constructor(parent?: Environment) {
    this.bindings = new Map<string, Type>();
    this.parent = parent;
  }

  declare(name: string, type: Type): Environment {
    this.bindings.set(name, type);
    return this;
  }

  lookup(name: string): Type | undefined {
    const here = this.bindings.get(name);
    if (here !== undefined) {
      return here;
    }
    return this.parent === undefined ? undefined : this.parent.lookup(name);
  }

  child(): Environment {
    return new Environment(this);
  }
}

export interface CheckStatistics {
  nodes: number;
  deepestScope: number;
}

export class Checker {
  readonly statistics: CheckStatistics = { nodes: 0, deepestScope: 0 };

  check(term: Term, env: Environment): Type {
    return this.infer(term, env, 0);
  }

  private infer(term: Term, env: Environment, depth: number): Type {
    this.statistics.nodes++;
    if (depth > this.statistics.deepestScope) {
      this.statistics.deepestScope = depth;
    }
    switch (term.kind) {
      case "int":
        return INT;
      case "bool":
        return BOOL;
      case "text":
        return TEXT;
      case "var": {
        const found = env.lookup(term.name);
        if (found === undefined) {
          throw new TypeError2(term, "unbound name " + term.name);
        }
        return found;
      }
      case "binary":
        return this.binary(term, env, depth);
      case "if": {
        const test = this.infer(term.test, env, depth);
        if (test.tag !== "bool") {
          throw new TypeError2(term.test, "a condition must be bool, not " + show(test));
        }
        const then = this.infer(term.then, env, depth);
        const otherwise = this.infer(term.otherwise, env, depth);
        if (assignable(otherwise, then)) {
          return then;
        }
        if (assignable(then, otherwise)) {
          return otherwise;
        }
        throw new TypeError2(term, "branches differ: " + show(then) + " and " + show(otherwise));
      }
      case "let": {
        const value = this.infer(term.value, env, depth);
        let declared = value;
        if (term.annotation !== undefined) {
          if (!assignable(value, term.annotation)) {
            throw new TypeError2(
              term.value,
              term.name + " is declared " + show(term.annotation) + " but its value is " + show(value),
            );
          }
          declared = term.annotation;
        }
        return this.infer(term.body, env.child().declare(term.name, declared), depth + 1);
      }
      case "lambda": {
        const inner = env.child();
        const seen = new Set<string>();
        for (const parameter of term.parameters) {
          if (seen.has(parameter.name)) {
            throw new TypeError2(term, "parameter " + parameter.name + " is repeated");
          }
          seen.add(parameter.name);
          inner.declare(parameter.name, parameter.type);
        }
        const result = this.infer(term.body, inner, depth + 1);
        return fn(
          term.parameters.map((parameter) => parameter.type),
          result,
        );
      }
      case "apply": {
        const callee = this.infer(term.callee, env, depth);
        if (callee.tag !== "function") {
          throw new TypeError2(term.callee, "cannot call a value of type " + show(callee));
        }
        if (callee.parameters.length !== term.args.length) {
          throw new TypeError2(
            term,
            "expected " + String(callee.parameters.length) + " arguments, got " + String(term.args.length),
          );
        }
        for (let i = 0; i < term.args.length; i++) {
          const actual = this.infer(term.args[i], env, depth);
          if (!assignable(actual, callee.parameters[i])) {
            throw new TypeError2(
              term.args[i],
              "argument " + String(i + 1) + " should be " + show(callee.parameters[i]) + ", not " + show(actual),
            );
          }
        }
        return callee.result;
      }
      case "list": {
        if (term.items.length === 0) {
          if (term.annotation === undefined) {
            throw new TypeError2(term, "an empty list needs an element type");
          }
          return listOf(term.annotation);
        }
        const first = term.annotation ?? this.infer(term.items[0], env, depth);
        for (const item of term.items) {
          const itemType = this.infer(item, env, depth);
          if (!assignable(itemType, first)) {
            throw new TypeError2(item, "list of " + show(first) + " cannot hold " + show(itemType));
          }
        }
        return listOf(first);
      }
      case "record": {
        const names = new Set<string>();
        const fields = term.fields.map((field) => {
          if (names.has(field.name)) {
            throw new TypeError2(term, "field " + field.name + " is repeated");
          }
          names.add(field.name);
          return { name: field.name, type: this.infer(field.value, env, depth) };
        });
        return record(fields);
      }
      case "member": {
        const target = this.infer(term.target, env, depth);
        if (target.tag === "list" && term.name === "length") {
          return INT;
        }
        if (target.tag !== "record") {
          throw new TypeError2(term, show(target) + " has no members");
        }
        const field = target.fields.find((candidate) => candidate.name === term.name);
        if (field === undefined) {
          throw new TypeError2(term, "no field " + term.name + " in " + show(target));
        }
        return field.type;
      }
    }
  }

  private binary(term: Term & { kind: "binary" }, env: Environment, depth: number): Type {
    const left = this.infer(term.left, env, depth);
    const right = this.infer(term.right, env, depth);
    const operands = show(left) + " " + term.op + " " + show(right);
    switch (term.op) {
      case "+":
        if (left.tag === "text" && right.tag === "text") {
          return TEXT;
        }
        if (left.tag === "list" && sameType(left, right)) {
          return left;
        }
        if (left.tag === "int" && right.tag === "int") {
          return INT;
        }
        break;
      case "-":
      case "*":
      case "/":
        if (left.tag === "int" && right.tag === "int") {
          return INT;
        }
        break;
      case "<":
      case "<=":
        if (left.tag === "int" && right.tag === "int") {
          return BOOL;
        }
        break;
      case "==":
        if (sameType(left, right) && left.tag !== "function") {
          return BOOL;
        }
        break;
      case "and":
      case "or":
        if (left.tag === "bool" && right.tag === "bool") {
          return BOOL;
        }
        break;
      default:
        throw new TypeError2(term, "unknown operator " + term.op);
    }
    throw new TypeError2(term, "no operator for " + operands);
  }
}
