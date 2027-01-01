import { QueryError, tokenize } from "./tokens.ts";
import type { Token } from "./tokens.ts";

export type Literal = string | number | boolean;

export type Comparison = "=" | "<>" | "<" | "<=" | ">" | ">=";

export type Condition =
  | { readonly kind: "compare"; readonly column: string; readonly op: Comparison; readonly value: Literal }
  | { readonly kind: "in"; readonly column: string; readonly values: readonly Literal[] }
  | { readonly kind: "like"; readonly column: string; readonly pattern: string }
  | { readonly kind: "and"; readonly left: Condition; readonly right: Condition }
  | { readonly kind: "or"; readonly left: Condition; readonly right: Condition }
  | { readonly kind: "not"; readonly inner: Condition };

export type AggregateName = "count" | "sum" | "avg" | "min" | "max";

export type Selection =
  | { readonly kind: "column"; readonly column: string; readonly label: string }
  | { readonly kind: "aggregate"; readonly fn: AggregateName; readonly column: string | null; readonly label: string };

export interface OrderKey {
  readonly label: string;
  readonly descending: boolean;
}

export interface Query {
  readonly selections: readonly Selection[];
  readonly all: boolean;
  readonly table: string;
  readonly where: Condition | null;
  readonly groupBy: readonly string[];
  readonly orderBy: readonly OrderKey[];
  readonly limit: number | null;
}

const AGGREGATES: readonly string[] = ["count", "sum", "avg", "min", "max"];

class Parser {
  private readonly tokens: Token[];
  private index = 0;

  constructor(text: string) {
    this.tokens = tokenize(text);
  }

  private peek(): Token {
    return this.tokens[this.index];
  }

  private next(): Token {
    const token = this.tokens[this.index];
    if (token.type !== "end") {
      this.index++;
    }
    return token;
  }

  private isKeyword(word: string): boolean {
    const token = this.peek();
    return token.type === "word" && token.text.toLowerCase() === word;
  }

  private accept(word: string): boolean {
    if (this.isKeyword(word)) {
      this.index++;
      return true;
    }
    return false;
  }

  private expectKeyword(word: string): void {
    if (!this.accept(word)) {
      throw new QueryError("expected " + word.toUpperCase(), this.peek().position);
    }
  }

  private acceptSymbol(symbol: string): boolean {
    const token = this.peek();
    if (token.type === "symbol" && token.text === symbol) {
      this.index++;
      return true;
    }
    return false;
  }

  private expectSymbol(symbol: string): void {
    if (!this.acceptSymbol(symbol)) {
      throw new QueryError("expected '" + symbol + "'", this.peek().position);
    }
  }

  private name(what: string): string {
    const token = this.next();
    if (token.type !== "word") {
      throw new QueryError("expected " + what, token.position);
    }
    return token.text;
  }

  private literal(): Literal {
    const token = this.next();
    if (token.type === "number") {
      const value = Number(token.text);
      if (Number.isNaN(value)) {
        throw new QueryError("bad number " + token.text, token.position);
      }
      return value;
    }
    if (token.type === "string") {
      return token.text;
    }
    if (token.type === "word" && (token.text === "true" || token.text === "false")) {
      return token.text === "true";
    }
    throw new QueryError("expected a value", token.position);
  }

  parse(): Query {
    this.expectKeyword("select");
    const selections: Selection[] = [];
    let all = false;
    if (this.acceptSymbol("*")) {
      all = true;
    } else {
      selections.push(this.selection());
      while (this.acceptSymbol(",")) {
        selections.push(this.selection());
      }
    }
    this.expectKeyword("from");
    const table = this.name("a table name");
    const where = this.accept("where") ? this.or() : null;
    const groupBy: string[] = [];
    if (this.accept("group")) {
      this.expectKeyword("by");
      groupBy.push(this.name("a column"));
      while (this.acceptSymbol(",")) {
        groupBy.push(this.name("a column"));
      }
    }
    const orderBy: OrderKey[] = [];
    if (this.accept("order")) {
      this.expectKeyword("by");
      do {
        const label = this.name("a column");
        const descending = this.accept("desc");
        orderBy.push({ label, descending });
      } while (this.acceptSymbol(","));
    }
    let limit: number | null = null;
    if (this.accept("limit")) {
      const token = this.next();
      limit = Number(token.text);
      if (token.type !== "number" || !Number.isInteger(limit) || limit < 0) {
        throw new QueryError("LIMIT needs a non-negative integer", token.position);
      }
    }
    const rest = this.peek();
    if (rest.type !== "end") {
      throw new QueryError("unexpected '" + rest.text + "'", rest.position);
    }
    return { selections, all, table, where, groupBy, orderBy, limit };
  }

  private selection(): Selection {
    const first = this.name("a column");
    let selection: Selection;
    const lower = first.toLowerCase();
    if (AGGREGATES.includes(lower) && this.acceptSymbol("(")) {
      const column = this.acceptSymbol("*") ? null : this.name("a column");
      this.expectSymbol(")");
      selection = { kind: "aggregate", fn: lower as AggregateName, column, label: lower + "(" + (column ?? "*") + ")" };
    } else {
      selection = { kind: "column", column: first, label: first };
    }
    if (this.accept("as")) {
      return { ...selection, label: this.name("an alias") };
    }
    return selection;
  }

  private or(): Condition {
    let left = this.and();
    while (this.accept("or")) {
      left = { kind: "or", left, right: this.and() };
    }
    return left;
  }

  private and(): Condition {
    let left = this.unary();
    while (this.accept("and")) {
      left = { kind: "and", left, right: this.unary() };
    }
    return left;
  }

  private unary(): Condition {
    if (this.accept("not")) {
      return { kind: "not", inner: this.unary() };
    }
    if (this.acceptSymbol("(")) {
      const inner = this.or();
      this.expectSymbol(")");
      return inner;
    }
    const column = this.name("a column");
    if (this.accept("in")) {
      this.expectSymbol("(");
      const values = [this.literal()];
      while (this.acceptSymbol(",")) {
        values.push(this.literal());
      }
      this.expectSymbol(")");
      return { kind: "in", column, values };
    }
    if (this.accept("like")) {
      const token = this.next();
      if (token.type !== "string") {
        throw new QueryError("LIKE needs a string pattern", token.position);
      }
      return { kind: "like", column, pattern: token.text };
    }
    const operator = this.next();
    if (operator.type !== "symbol" || !["=", "<>", "!=", "<", "<=", ">", ">="].includes(operator.text)) {
      throw new QueryError("expected a comparison", operator.position);
    }
    const op = (operator.text === "!=" ? "<>" : operator.text) as Comparison;
    return { kind: "compare", column, op, value: this.literal() };
  }
}

export function parseQuery(text: string): Query {
  return new Parser(text).parse();
}
