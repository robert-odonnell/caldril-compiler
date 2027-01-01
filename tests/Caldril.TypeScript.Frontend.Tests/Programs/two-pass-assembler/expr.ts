import { AsmError } from "./lexer.ts";
import type { Token } from "./lexer.ts";

export type Expr =
  | { readonly kind: "number"; readonly value: number }
  | { readonly kind: "symbol"; readonly name: string }
  | { readonly kind: "negate"; readonly operand: Expr }
  | { readonly kind: "binary"; readonly op: string; readonly left: Expr; readonly right: Expr };

/** A cursor over the tokens of one line, with a recursive-descent parser for operand expressions. */
export class TokenCursor {
  readonly line: number;
  private readonly tokens: readonly Token[];
  private index = 0;

  constructor(tokens: readonly Token[], line: number) {
    this.tokens = tokens;
    this.line = line;
  }

  get done(): boolean {
    return this.index >= this.tokens.length;
  }

  next(): Token | undefined {
    const token = this.tokens.at(this.index);
    if (token !== undefined) this.index += 1;
    return token;
  }

  /** Consumes the punctuation if it is next. */
  accept(punct: string): boolean {
    const token = this.tokens.at(this.index);
    const found = token !== undefined && token.kind === "punct" && token.text === punct;
    if (found) this.index += 1;
    return found;
  }

  /** Consumes a string literal if one is next. */
  acceptString(): string | undefined {
    const token = this.tokens.at(this.index);
    if (token === undefined || token.kind !== "string") return undefined;
    this.index += 1;
    return token.text;
  }

  fail(message: string): AsmError {
    return new AsmError(this.line, message);
  }

  /** expression := term (("+" | "-") term)*, and term := factor (("*" | "/") factor)* */
  expression(): Expr {
    return this.chain(["+", "-"], () => this.chain(["*", "/"], () => this.factor()));
  }

  /** A left-associative run of operands joined by any of the operators. */
  private chain(operators: readonly string[], operand: () => Expr): Expr {
    let left = operand();
    for (;;) {
      const op = operators.find((candidate) => this.accept(candidate));
      if (op === undefined) return left;
      left = { kind: "binary", op, left, right: operand() };
    }
  }

  /** factor := number | symbol | "-" factor | "(" expression ")" */
  private factor(): Expr {
    if (this.accept("-")) return { kind: "negate", operand: this.factor() };
    if (this.accept("(")) {
      const inner = this.expression();
      if (!this.accept(")")) throw this.fail("missing ')'");
      return inner;
    }
    const token = this.next();
    if (token !== undefined && token.kind === "number") return { kind: "number", value: token.value };
    if (token !== undefined && token.kind === "name") return { kind: "symbol", name: token.text };
    throw this.fail(token === undefined ? "missing operand" : "expected a number or a symbol");
  }
}

/** The value of an expression once the symbols it names are known. */
export function evaluate(expr: Expr, symbols: ReadonlyMap<string, number>, line: number): number {
  switch (expr.kind) {
    case "number":
      return expr.value;
    case "symbol": {
      const value = symbols.get(expr.name);
      if (value === undefined) throw new AsmError(line, `undefined symbol ${expr.name}`);
      return value;
    }
    case "negate":
      return -evaluate(expr.operand, symbols, line);
    case "binary": {
      const left = evaluate(expr.left, symbols, line);
      const right = evaluate(expr.right, symbols, line);
      if (expr.op === "+") return left + right;
      if (expr.op === "-") return left - right;
      if (expr.op === "*") return left * right;
      if (right === 0) throw new AsmError(line, "division by zero in an expression");
      return Math.trunc(left / right);
    }
    default: {
      const unreachable: never = expr;
      return unreachable;
    }
  }
}
