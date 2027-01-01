import type { FunctionDecl } from "./nodes.ts";

export type Value = number | string | boolean | Closure;

export class Closure {
  constructor(
    readonly decl: FunctionDecl,
    readonly scope: Environment,
  ) {}
}

export class RuntimeError extends Error {
  constructor(message: string, readonly line: number) {
    super(`line ${line}: ${message}`);
  }
}

export class Environment {
  private readonly values = new Map<string, Value>();

  constructor(private readonly parent: Environment | null = null) {}

  define(name: string, value: Value): void {
    this.values.set(name, value);
  }

  lookup(name: string, line: number): Value {
    const value = this.values.get(name);
    if (value !== undefined) {
      return value;
    }
    if (this.parent !== null) {
      return this.parent.lookup(name, line);
    }
    throw new RuntimeError(`undefined variable '${name}'`, line);
  }

  assign(name: string, value: Value, line: number): void {
    if (this.values.has(name)) {
      this.values.set(name, value);
    } else if (this.parent !== null) {
      this.parent.assign(name, value, line);
    } else {
      throw new RuntimeError(`assignment to undeclared '${name}'`, line);
    }
  }
}

export function show(value: Value): string {
  if (value instanceof Closure) {
    return `<fn ${value.decl.name}>`;
  }
  return String(value);
}
