import type { Token } from "./lexer.ts";
import {
  Assign, Binary, Block, Call, type Expr, ExprStmt, FunctionDecl, If, Let, Literal, Print, Return, type Stmt, Unary, Variable, While,
} from "./nodes.ts";

const PRECEDENCE: Record<string, number | undefined> = {
  "||": 1,
  "&&": 2,
  "==": 3,
  "!=": 3,
  "<": 4,
  "<=": 4,
  ">": 4,
  ">=": 4,
  "+": 5,
  "-": 5,
  "*": 6,
  "/": 6,
  "%": 6,
};

export class SyntaxFailure extends Error {}

export class Parser {
  private current = 0;

  constructor(private readonly tokens: Token[]) {}

  parseProgram(): Stmt[] {
    const statements: Stmt[] = [];
    while (this.peek().type !== "eof") {
      statements.push(this.statement());
    }
    return statements;
  }

  private peek(): Token {
    const token = this.tokens.at(this.current);
    if (token === undefined) throw new Error("Missing end token");
    return token;
  }

  private advance(): Token {
    const token = this.peek();
    if (token.type !== "eof") {
      this.current++;
    }
    return token;
  }

  private check(value: string): boolean {
    const token = this.peek();
    return (token.type === "symbol" || token.type === "keyword") && token.value === value;
  }

  private match(value: string): boolean {
    if (this.check(value)) {
      this.advance();
      return true;
    }
    return false;
  }

  private expect(value: string): Token {
    if (!this.check(value)) {
      const token = this.peek();
      throw new SyntaxFailure(`line ${token.line}: expected '${value}' but found '${token.value}'`);
    }
    return this.advance();
  }

  private expectName(): string {
    const token = this.advance();
    if (token.type !== "name") {
      throw new SyntaxFailure(`line ${token.line}: expected a name but found '${token.value}'`);
    }
    return token.value;
  }

  private statement(): Stmt {
    const line = this.peek().line;
    if (this.match("let")) {
      const name = this.expectName();
      this.expect("=");
      const init = this.expression(0);
      this.expect(";");
      return new Let(line, name, init);
    }
    if (this.match("print")) {
      const value = this.expression(0);
      this.expect(";");
      return new Print(line, value);
    }
    if (this.match("if")) {
      const condition = this.expression(0);
      const then = this.block();
      let otherwise: Stmt | null = null;
      if (this.match("else")) {
        otherwise = this.check("if") ? this.statement() : this.block();
      }
      return new If(line, condition, then, otherwise);
    }
    if (this.match("while")) {
      const condition = this.expression(0);
      return new While(line, condition, this.block());
    }
    if (this.match("return")) {
      const value = this.expression(0);
      this.expect(";");
      return new Return(line, value);
    }
    if (this.match("fn")) {
      const name = this.expectName();
      this.expect("(");
      const params: string[] = [];
      if (!this.check(")")) {
        do {
          params.push(this.expectName());
        } while (this.match(","));
      }
      this.expect(")");
      return new FunctionDecl(line, name, params, this.block());
    }
    if (this.check("{")) {
      return this.block();
    }
    const token = this.peek();
    if (token.type === "name" && this.tokens.at(this.current + 1)?.value === "=") {
      this.advance();
      this.advance();
      const value = this.expression(0);
      this.expect(";");
      return new Assign(line, token.value, value);
    }
    const expr = this.expression(0);
    this.expect(";");
    return new ExprStmt(line, expr);
  }

  private block(): Block {
    const line = this.expect("{").line;
    const body: Stmt[] = [];
    while (!this.check("}")) {
      if (this.peek().type === "eof") {
        throw new SyntaxFailure(`line ${line}: unterminated block`);
      }
      body.push(this.statement());
    }
    this.expect("}");
    return new Block(line, body);
  }

  private expression(minPrecedence: number): Expr {
    let left = this.unary();
    while (true) {
      const token = this.peek();
      const precedence = token.type === "symbol" ? PRECEDENCE[token.value] : undefined;
      if (precedence === undefined || precedence <= minPrecedence) {
        return left;
      }
      this.advance();
      const right = this.expression(precedence);
      left = new Binary(token.line, token.value, left, right);
    }
  }

  private unary(): Expr {
    const token = this.peek();
    if (this.match("-") || this.match("!")) {
      return new Unary(token.line, token.value, this.unary());
    }
    return this.call();
  }

  private call(): Expr {
    let expr = this.primary();
    while (this.check("(")) {
      const line = this.advance().line;
      const args: Expr[] = [];
      if (!this.check(")")) {
        do {
          args.push(this.expression(0));
        } while (this.match(","));
      }
      this.expect(")");
      expr = new Call(line, expr, args);
    }
    return expr;
  }

  private primary(): Expr {
    const token = this.advance();
    switch (token.type) {
      case "number":
        return new Literal(token.line, parseInt(token.value, 10));
      case "string":
        return new Literal(token.line, token.value);
      case "name":
        return new Variable(token.line, token.value);
      case "keyword":
        if (token.value === "true" || token.value === "false") {
          return new Literal(token.line, token.value === "true");
        }
        break;
      case "symbol":
        if (token.value === "(") {
          const inner = this.expression(0);
          this.expect(")");
          return inner;
        }
        break;
    }
    throw new SyntaxFailure(`line ${token.line}: unexpected '${token.value}'`);
  }
}
