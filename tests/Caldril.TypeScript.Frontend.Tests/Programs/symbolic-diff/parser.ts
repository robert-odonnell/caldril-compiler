import { FUNCTIONS, add, call, div, mul, neg, num, pow, variable } from "./expr.ts";
import type { Expr } from "./expr.ts";

export class ExprSyntaxError extends Error {
  readonly offset: number;

  constructor(message: string, offset: number) {
    super(message);
    this.name = "ExprSyntaxError";
    this.offset = offset;
  }
}

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

function isLetter(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z");
}

/**
 * expr  := term (("+" | "-") term)*     term  := unary (("*" | "/") unary)*
 * unary := "-" unary | power            power := atom ("^" digits)?
 * atom  := digits | name | function "(" expr ")" | "(" expr ")"
 */
class Parser {
  private readonly text: string;
  private pos = 0;

  constructor(text: string) {
    this.text = text;
  }

  parse(): Expr {
    const expr = this.expr();
    if (this.pos < this.text.length) {
      throw this.unexpected();
    }
    return expr;
  }

  /** The next character after any blanks, or "" at the end. */
  private peek(): string {
    while (this.pos < this.text.length && this.text[this.pos] === " ") {
      this.pos++;
    }
    return this.pos < this.text.length ? this.text[this.pos] : "";
  }

  private unexpected(): ExprSyntaxError {
    const ch = this.peek();
    return new ExprSyntaxError(ch === "" ? "unexpected end of input" : `unexpected '${ch}'`, this.pos);
  }

  private expr(): Expr {
    let left = this.term();
    for (;;) {
      const op = this.peek();
      if (op !== "+" && op !== "-") {
        return left;
      }
      this.pos++;
      const right = this.term();
      left = add(left, op === "+" ? right : neg(right));
    }
  }

  private term(): Expr {
    let left = this.unary();
    for (;;) {
      const op = this.peek();
      if (op !== "*" && op !== "/") {
        return left;
      }
      this.pos++;
      const right = this.unary();
      left = op === "*" ? mul(left, right) : div(left, right);
    }
  }

  private unary(): Expr {
    if (this.peek() === "-") {
      this.pos++;
      return neg(this.unary());
    }
    return this.power();
  }

  private power(): Expr {
    const base = this.atom();
    if (this.peek() !== "^") {
      return base;
    }
    this.pos++;
    if (!isDigit(this.peek())) {
      throw new ExprSyntaxError("an exponent is a non-negative whole number", this.pos);
    }
    return pow(base, parseInt(this.run(isDigit), 10));
  }

  private atom(): Expr {
    const ch = this.peek();
    const start = this.pos;
    if (ch === "(") {
      this.pos++;
      const inner = this.expr();
      if (this.peek() !== ")") {
        throw new ExprSyntaxError(`missing ')' for the '(' at ${start}`, this.pos);
      }
      this.pos++;
      return inner;
    }
    if (isDigit(ch)) {
      return num(parseInt(this.run(isDigit), 10));
    }
    if (isLetter(ch)) {
      const name = this.run(isLetter);
      if (this.peek() !== "(") {
        return variable(name);
      }
      const fn = FUNCTIONS.find((candidate) => candidate === name);
      if (fn === undefined) {
        throw new ExprSyntaxError(`unknown function '${name}'`, start);
      }
      return call(fn, this.atom());
    }
    throw this.unexpected();
  }

  /** Consumes the longest run of characters passing the test. */
  private run(test: (ch: string) => boolean): string {
    const start = this.pos;
    while (this.pos < this.text.length && test(this.text[this.pos])) {
      this.pos++;
    }
    return this.text.slice(start, this.pos);
  }
}

export function parseExpr(text: string): Expr {
  return new Parser(text).parse();
}
