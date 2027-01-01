import { type Token, type TokenKind, tokenize, ParseError } from "./tokens.ts";
import type { Expr } from "./ast.ts";

// expression := term (("+" | "-") term)*
// term       := unary (("*" | "/" | "%") unary)*
// unary      := "-" unary | power
// power      := primary ("^" unary)?
// primary    := number | ident | ident "(" args ")" | "(" expression ")"
export class Parser {
  private readonly tokens: Token[];
  private index = 0;

  constructor(source: string) {
    this.tokens = tokenize(source);
  }

  parse(): Expr {
    const expr = this.parseExpression();
    const token = this.peek();
    if (token.kind !== "end") {
      throw new ParseError(`unexpected '${token.text}'`, token.pos);
    }
    return expr;
  }

  private peek(): Token {
    return this.tokens[this.index];
  }

  private next(): Token {
    const token = this.tokens[this.index];
    this.index++;
    return token;
  }

  private isOp(...ops: string[]): boolean {
    const token = this.peek();
    return token.kind === "op" && ops.includes(token.text);
  }

  private expect(kind: TokenKind): Token {
    const token = this.next();
    if (token.kind !== kind) {
      const found = token.kind === "end" ? "end of input" : `'${token.text}'`;
      throw new ParseError(`expected ${kind} but found ${found}`, token.pos);
    }
    return token;
  }

  private parseExpression(): Expr {
    let left = this.parseTerm();
    while (this.isOp("+", "-")) {
      const op = this.next().text;
      const right = this.parseTerm();
      left = { kind: "bin", op, left, right };
    }
    return left;
  }

  private parseTerm(): Expr {
    let left = this.parseUnary();
    while (this.isOp("*", "/", "%")) {
      const op = this.next().text;
      const right = this.parseUnary();
      left = { kind: "bin", op, left, right };
    }
    return left;
  }

  private parseUnary(): Expr {
    if (this.isOp("-")) {
      this.next();
      return { kind: "neg", operand: this.parseUnary() };
    }
    return this.parsePower();
  }

  private parsePower(): Expr {
    const base = this.parsePrimary();
    if (this.isOp("^")) {
      this.next();
      return { kind: "bin", op: "^", left: base, right: this.parseUnary() };
    }
    return base;
  }

  private parsePrimary(): Expr {
    const token = this.next();
    switch (token.kind) {
      case "number": {
        const value = Number(token.text);
        if (Number.isNaN(value)) {
          throw new ParseError(`bad number '${token.text}'`, token.pos);
        }
        return { kind: "num", value };
      }
      case "ident": {
        if (this.peek().kind !== "lparen") {
          return { kind: "var", name: token.text };
        }
        this.next();
        const args: Expr[] = [];
        if (this.peek().kind !== "rparen") {
          args.push(this.parseExpression());
          while (this.peek().kind === "comma") {
            this.next();
            args.push(this.parseExpression());
          }
        }
        this.expect("rparen");
        return { kind: "call", fn: token.text, args };
      }
      case "lparen": {
        const inner = this.parseExpression();
        this.expect("rparen");
        return inner;
      }
      default:
        if (token.kind === "end") {
          throw new ParseError("unexpected end of input", token.pos);
        }
        throw new ParseError(`unexpected '${token.text}'`, token.pos);
    }
  }
}
