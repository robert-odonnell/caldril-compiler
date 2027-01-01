import { SyntaxError2, tokenize } from "./lexer.ts";
import type { Token } from "./lexer.ts";

export type Expr =
  | { readonly kind: "number"; readonly value: number }
  | { readonly kind: "variable"; readonly name: string; readonly column: number }
  | { readonly kind: "unary"; readonly op: string; readonly operand: Expr }
  | { readonly kind: "postfix"; readonly op: string; readonly operand: Expr }
  | { readonly kind: "binary"; readonly op: string; readonly left: Expr; readonly right: Expr; readonly column: number }
  | { readonly kind: "conditional"; readonly test: Expr; readonly then: Expr; readonly otherwise: Expr }
  | { readonly kind: "call"; readonly name: string; readonly args: readonly Expr[]; readonly column: number };

interface InfixRule {
  readonly left: number;
  readonly right: number;
}

// Binding powers: a higher number binds tighter. A right-associative operator has
// a right power below its left power.
const INFIX = new Map<string, InfixRule>([
  ["?", { left: 2, right: 1 }],
  ["||", { left: 3, right: 4 }],
  ["&&", { left: 5, right: 6 }],
  ["==", { left: 7, right: 8 }],
  ["!=", { left: 7, right: 8 }],
  ["<", { left: 9, right: 10 }],
  ["<=", { left: 9, right: 10 }],
  [">", { left: 9, right: 10 }],
  [">=", { left: 9, right: 10 }],
  ["+", { left: 11, right: 12 }],
  ["-", { left: 11, right: 12 }],
  ["*", { left: 13, right: 14 }],
  ["/", { left: 13, right: 14 }],
  ["%", { left: 13, right: 14 }],
  ["^", { left: 18, right: 17 }],
]);

const PREFIX_POWER = 15;
const POSTFIX_POWER = 19;

export class Parser {
  private readonly tokens: Token[];
  private index = 0;

  constructor(source: string) {
    this.tokens = tokenize(source);
  }

  parse(): Expr {
    const expr = this.expression(0);
    const rest = this.peek();
    if (rest.kind !== "end") {
      throw new SyntaxError2(rest.column, "unexpected '" + rest.text + "'");
    }
    return expr;
  }

  private peek(): Token {
    return this.tokens[this.index];
  }

  private advance(): Token {
    const token = this.tokens[this.index];
    if (token.kind !== "end") {
      this.index++;
    }
    return token;
  }

  private expectOperator(text: string): void {
    const token = this.advance();
    if (token.kind !== "operator" || token.text !== text) {
      throw new SyntaxError2(token.column, "expected '" + text + "'");
    }
  }

  private expression(minimumPower: number): Expr {
    let left = this.prefix();
    for (;;) {
      const token = this.peek();
      if (token.kind !== "operator") {
        break;
      }
      if (token.text === "!") {
        if (POSTFIX_POWER < minimumPower) {
          break;
        }
        this.advance();
        left = { kind: "postfix", op: "!", operand: left };
        continue;
      }
      const rule = INFIX.get(token.text);
      if (rule === undefined || rule.left < minimumPower) {
        break;
      }
      this.advance();
      if (token.text === "?") {
        const then = this.expression(0);
        this.expectOperator(":");
        const otherwise = this.expression(rule.right);
        left = { kind: "conditional", test: left, then, otherwise };
      } else {
        const right = this.expression(rule.right);
        left = { kind: "binary", op: token.text, left, right, column: token.column };
      }
    }
    return left;
  }

  private prefix(): Expr {
    const token = this.advance();
    switch (token.kind) {
      case "number":
        return { kind: "number", value: Number(token.text) };
      case "name": {
        if (this.peek().kind === "lparen") {
          this.advance();
          const args: Expr[] = [];
          if (this.peek().kind !== "rparen") {
            args.push(this.expression(0));
            while (this.peek().kind === "comma") {
              this.advance();
              args.push(this.expression(0));
            }
          }
          const close = this.advance();
          if (close.kind !== "rparen") {
            throw new SyntaxError2(close.column, "expected ')' to close the call of " + token.text);
          }
          return { kind: "call", name: token.text, args, column: token.column };
        }
        return { kind: "variable", name: token.text, column: token.column };
      }
      case "lparen": {
        const inner = this.expression(0);
        const close = this.advance();
        if (close.kind !== "rparen") {
          throw new SyntaxError2(close.column, "expected ')'");
        }
        return inner;
      }
      case "operator":
        if (token.text === "-" || token.text === "+" || token.text === "!") {
          const operand = this.expression(PREFIX_POWER);
          return { kind: "unary", op: token.text, operand };
        }
        throw new SyntaxError2(token.column, "unexpected '" + token.text + "'");
      case "end":
        throw new SyntaxError2(token.column, "unexpected end of input");
      default:
        throw new SyntaxError2(token.column, "unexpected '" + token.text + "'");
    }
  }
}

export function toPrefixForm(expr: Expr): string {
  switch (expr.kind) {
    case "number":
      return String(expr.value);
    case "variable":
      return expr.name;
    case "unary":
      return "(" + expr.op + " " + toPrefixForm(expr.operand) + ")";
    case "postfix":
      return "(post" + expr.op + " " + toPrefixForm(expr.operand) + ")";
    case "binary":
      return "(" + expr.op + " " + toPrefixForm(expr.left) + " " + toPrefixForm(expr.right) + ")";
    case "conditional":
      return (
        "(if " + toPrefixForm(expr.test) + " " + toPrefixForm(expr.then) + " " + toPrefixForm(expr.otherwise) + ")"
      );
    case "call":
      return "(" + [expr.name, ...expr.args.map(toPrefixForm)].join(" ") + ")";
  }
}

export function countNodes(expr: Expr): number {
  switch (expr.kind) {
    case "number":
    case "variable":
      return 1;
    case "unary":
    case "postfix":
      return 1 + countNodes(expr.operand);
    case "binary":
      return 1 + countNodes(expr.left) + countNodes(expr.right);
    case "conditional":
      return 1 + countNodes(expr.test) + countNodes(expr.then) + countNodes(expr.otherwise);
    case "call":
      return expr.args.reduce((total, arg) => total + countNodes(arg), 1);
  }
}
