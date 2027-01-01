import type { BinaryOperator, Expression, Statement } from "./ast.ts";
import { tokenize, type Diagnostic, type Punctuation, type Token } from "./tokens.ts";

const precedence: Readonly<Record<BinaryOperator, readonly [left: number, right: number]>> = {
  "==": [1, 2],
  "<": [3, 4],
  ">": [3, 4],
  "+": [5, 6],
  "-": [5, 6],
  "*": [7, 8],
  "/": [7, 8],
  "^": [12, 11],
};

class SyntaxProblem extends Error {
  constructor(message: string, readonly token: Token) {
    super(message);
  }
}

export interface ParseResult {
  readonly statements: readonly Statement[];
  readonly diagnostics: readonly Diagnostic[];
}

export class Parser {
  private readonly tokens: Token[];
  private readonly diagnostics: Diagnostic[] = [];
  private index = 0;

  static parse(source: string): ParseResult {
    return new Parser(source).program();
  }

  private constructor(source: string) {
    this.tokens = Array.from(tokenize(source, this.diagnostics));
  }

  private get current(): Token {
    const token = this.tokens.at(this.index);
    if (token === undefined) throw new Error("Missing end token");
    return token;
  }

  private get isAtEnd(): boolean {
    return this.current.kind === "end";
  }

  private isAt(text: Punctuation, ahead = 0): boolean {
    const token = this.tokens[this.index + ahead];
    return token?.kind === "punctuation" && token.text === text;
  }

  private accept(text: Punctuation): Token | undefined {
    return this.isAt(text) ? this.tokens[this.index++] : undefined;
  }

  private expect(text: Punctuation): Token {
    const found = this.accept(text);
    if (found) return found;
    throw new SyntaxProblem(`expected '${text}' but found ${describe(this.current)}`, this.current);
  }

  private program(): ParseResult {
    const statements: Statement[] = [];
    while (!this.isAtEnd) {
      try {
        statements.push(this.statement());
        if (!this.isAtEnd) this.expect(";");
      } catch (error) {
        if (!(error instanceof SyntaxProblem)) throw error;
        const { message, token: { start, end } } = error;
        this.diagnostics.push({ message, start, end });
        while (!this.isAtEnd && !this.accept(";")) this.index++;
      }
    }
    return { statements, diagnostics: this.diagnostics.sort((a, b) => a.start - b.start) };
  }

  private statement(): Statement {
    const first = this.current;
    if (first.kind === "name" && this.isAt("=", 1)) {
      this.index += 2;
      const value = this.expression();
      return { kind: "assignment", name: first.text, value, start: first.start, end: value.end };
    }
    const value = this.expression();
    if (value.kind === "call" && this.accept("=")) {
      const parameters = value.args.map(arg => {
        if (arg.kind === "name") return arg.name;
        this.diagnostics.push({ message: "a parameter must be a name", start: arg.start, end: arg.end });
        return "_";
      });
      const body = this.expression();
      return { kind: "function", name: value.callee, parameters, body, start: value.start, end: body.end };
    }
    return { kind: "expression", value, start: value.start, end: value.end };
  }

  private expression(minimum = 0): Expression {
    let left = this.prefix();
    for (;;) {
      const token = this.current;
      if (token.kind !== "punctuation") return left;
      const operator = token.text;
      if (operator === "+" || operator === "-" || operator === "*" || operator === "/" ||
          operator === "^" || operator === "<" || operator === ">" || operator === "==") {
        const [leftPower, rightPower] = precedence[operator];
        if (leftPower < minimum) return left;
        this.index++;
        const right = this.expression(rightPower);
        left = { kind: "binary", operator, left, right, start: left.start, end: right.end };
      } else if (token.text === "?" && minimum === 0) {
        this.index++;
        const then = this.expression();
        this.expect(":");
        const otherwise = this.expression();
        left = { kind: "conditional", test: left, then, otherwise, start: left.start, end: otherwise.end };
      } else {
        return left;
      }
    }
  }

  private prefix(): Expression {
    const token = this.current;
    this.index++;
    switch (token.kind) {
      case "number":
      case "string":
        return { kind: "literal", value: token.value, start: token.start, end: token.end };
      case "name": {
        const { text, start, end } = token;
        if (!this.accept("(")) return { kind: "name", name: text, start, end };
        const args: Expression[] = [];
        while (!this.isAt(")")) {
          args.push(this.expression());
          if (!this.accept(",")) break;
        }
        return { kind: "call", callee: text, args, start, end: this.expect(")").end };
      }
      case "punctuation":
        if (token.text === "-") {
          const operand = this.expression(9);
          return { kind: "negate", operand, start: token.start, end: operand.end };
        }
        if (token.text === "(") {
          const inner = this.expression();
          const { end } = this.expect(")");
          const start = token.start;
          switch (inner.kind) {
            case "literal": return { kind: "literal", value: inner.value, start, end };
            case "name": return { kind: "name", name: inner.name, start, end };
            case "negate": return { kind: "negate", operand: inner.operand, start, end };
            case "binary": return { kind: "binary", operator: inner.operator, left: inner.left, right: inner.right, start, end };
            case "conditional": return { kind: "conditional", test: inner.test, then: inner.then, otherwise: inner.otherwise, start, end };
            case "call": return { kind: "call", callee: inner.callee, args: inner.args, start, end };
            case "error": return { kind: "error", start, end };
          }
        }
    }
    this.index--;
    throw new SyntaxProblem(`expected an expression but found ${describe(token)}`, token);
  }
}

function describe(token: Token): string {
  return token.kind === "end" ? "the end" : token.kind === "punctuation" || token.kind === "name" ? `'${token.text}'` : `${token.kind} ${token.value}`;
}
