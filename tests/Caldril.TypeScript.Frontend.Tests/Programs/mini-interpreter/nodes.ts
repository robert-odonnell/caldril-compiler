import { Closure, Environment, RuntimeError, show, type Value } from "./environment.ts";

export interface Output {
  write(line: string): void;
}

export interface Context {
  env: Environment;
  out: Output;
  steps: number;
}

export class ReturnSignal {
  constructor(readonly value: Value) {}
}

export abstract class Expr {
  constructor(readonly line: number) {}
  abstract evaluate(ctx: Context): Value;
}

export abstract class Stmt {
  constructor(readonly line: number) {}
  abstract execute(ctx: Context): void;
}

function asNumber(value: Value, line: number): number {
  if (typeof value !== "number") {
    throw new RuntimeError(`expected a number but got ${show(value)}`, line);
  }
  return value;
}

function asBoolean(value: Value, line: number): boolean {
  if (typeof value !== "boolean") {
    throw new RuntimeError(`expected a boolean but got ${show(value)}`, line);
  }
  return value;
}

export class Literal extends Expr {
  constructor(line: number, readonly value: Value) {
    super(line);
  }
  evaluate(_ctx: Context): Value {
    return this.value;
  }
}

export class Variable extends Expr {
  constructor(line: number, readonly name: string) {
    super(line);
  }
  evaluate(ctx: Context): Value {
    return ctx.env.lookup(this.name, this.line);
  }
}

export class Unary extends Expr {
  constructor(line: number, readonly op: string, readonly operand: Expr) {
    super(line);
  }
  evaluate(ctx: Context): Value {
    const value = this.operand.evaluate(ctx);
    if (this.op === "-") {
      return -asNumber(value, this.line);
    }
    return !asBoolean(value, this.line);
  }
}

export class Binary extends Expr {
  constructor(line: number, readonly op: string, readonly left: Expr, readonly right: Expr) {
    super(line);
  }

  evaluate(ctx: Context): Value {
    if (this.op === "&&") {
      return asBoolean(this.left.evaluate(ctx), this.line) && asBoolean(this.right.evaluate(ctx), this.line);
    }
    if (this.op === "||") {
      return asBoolean(this.left.evaluate(ctx), this.line) || asBoolean(this.right.evaluate(ctx), this.line);
    }
    const l = this.left.evaluate(ctx);
    const r = this.right.evaluate(ctx);
    if (this.op === "==") {
      return l === r;
    }
    if (this.op === "!=") {
      return l !== r;
    }
    if (this.op === "+" && (typeof l === "string" || typeof r === "string")) {
      return show(l) + show(r);
    }
    const a = asNumber(l, this.line);
    const b = asNumber(r, this.line);
    switch (this.op) {
      case "+": return a + b;
      case "-": return a - b;
      case "*": return a * b;
      case "/":
        if (b === 0) {
          throw new RuntimeError("division by zero", this.line);
        }
        return Math.floor(a / b);
      case "%": return a % b;
      case "<": return a < b;
      case "<=": return a <= b;
      case ">": return a > b;
      case ">=": return a >= b;
    }
    throw new RuntimeError(`unknown operator ${this.op}`, this.line);
  }
}

export class Call extends Expr {
  constructor(line: number, readonly callee: Expr, readonly args: readonly Expr[]) {
    super(line);
  }

  evaluate(ctx: Context): Value {
    const target = this.callee.evaluate(ctx);
    if (!(target instanceof Closure)) {
      throw new RuntimeError(`${show(target)} is not a function`, this.line);
    }
    const params = target.decl.params;
    if (params.length !== this.args.length) {
      throw new RuntimeError(`${target.decl.name} expects ${params.length} arguments, got ${this.args.length}`, this.line);
    }
    const scope = new Environment(target.scope);
    for (let i = 0; i < params.length; i++) {
      const name = params.at(i);
      const arg = this.args.at(i);
      if (name === undefined || arg === undefined) throw new RuntimeError("Missing argument", this.line);
      scope.define(name, arg.evaluate(ctx));
    }
    const saved = ctx.env;
    ctx.env = scope;
    try {
      target.decl.body.execute(ctx);
    } catch (signal) {
      if (signal instanceof ReturnSignal) {
        return signal.value;
      }
      throw signal;
    } finally {
      ctx.env = saved;
    }
    return 0;
  }
}

export class Let extends Stmt {
  constructor(line: number, readonly name: string, readonly init: Expr) {
    super(line);
  }
  execute(ctx: Context): void {
    ctx.env.define(this.name, this.init.evaluate(ctx));
  }
}

export class Assign extends Stmt {
  constructor(line: number, readonly name: string, readonly value: Expr) {
    super(line);
  }
  execute(ctx: Context): void {
    ctx.env.assign(this.name, this.value.evaluate(ctx), this.line);
  }
}

export class Print extends Stmt {
  constructor(line: number, readonly value: Expr) {
    super(line);
  }
  execute(ctx: Context): void {
    ctx.out.write(show(this.value.evaluate(ctx)));
  }
}

export class ExprStmt extends Stmt {
  constructor(line: number, readonly expr: Expr) {
    super(line);
  }
  execute(ctx: Context): void {
    this.expr.evaluate(ctx);
  }
}

export class Block extends Stmt {
  constructor(line: number, readonly body: readonly Stmt[]) {
    super(line);
  }
  execute(ctx: Context): void {
    const saved = ctx.env;
    ctx.env = new Environment(saved);
    try {
      for (const stmt of this.body) {
        stmt.execute(ctx);
      }
    } finally {
      ctx.env = saved;
    }
  }
}

export class If extends Stmt {
  constructor(line: number, readonly condition: Expr, readonly then: Stmt, readonly otherwise: Stmt | null) {
    super(line);
  }
  execute(ctx: Context): void {
    if (asBoolean(this.condition.evaluate(ctx), this.line)) {
      this.then.execute(ctx);
    } else if (this.otherwise !== null) {
      this.otherwise.execute(ctx);
    }
  }
}

export class While extends Stmt {
  constructor(line: number, readonly condition: Expr, readonly body: Stmt) {
    super(line);
  }
  execute(ctx: Context): void {
    while (asBoolean(this.condition.evaluate(ctx), this.line)) {
      ctx.steps++;
      if (ctx.steps > 10000) {
        throw new RuntimeError("step limit exceeded", this.line);
      }
      this.body.execute(ctx);
    }
  }
}

export class Return extends Stmt {
  constructor(line: number, readonly value: Expr) {
    super(line);
  }
  execute(ctx: Context): void {
    throw new ReturnSignal(this.value.evaluate(ctx));
  }
}

export class FunctionDecl extends Stmt {
  constructor(line: number, readonly name: string, readonly params: readonly string[], readonly body: Block) {
    super(line);
  }
  execute(ctx: Context): void {
    ctx.env.define(this.name, new Closure(this, ctx.env));
  }
}
