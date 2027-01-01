import { ParseError } from "./errors.ts";

export type Expr =
  | { readonly kind: "int"; readonly value: number }
  | { readonly kind: "bool"; readonly value: boolean }
  | { readonly kind: "nil" }
  | { readonly kind: "var"; readonly name: string; readonly column: number }
  | { readonly kind: "lambda"; readonly param: string; readonly body: Expr }
  | { readonly kind: "apply"; readonly fn: Expr; readonly arg: Expr }
  | { readonly kind: "let"; readonly recursive: boolean; readonly name: string; readonly value: Expr; readonly body: Expr }
  | { readonly kind: "if"; readonly test: Expr; readonly consequent: Expr; readonly alternative: Expr }
  | { readonly kind: "pair"; readonly first: Expr; readonly second: Expr };

interface Token {
  readonly kind: "int" | "name" | "symbol" | "end";
  readonly text: string;
  readonly column: number;
}

const KEYWORDS: readonly string[] = ["fun", "let", "rec", "in", "if", "then", "else", "true", "false"];
/** Two-character symbols come first, so that -> is not read as - and >. */
const SYMBOLS: readonly string[] = ["->", "::", "(", ")", "[", "]", ",", ";", "=", "<", "+", "-", "*"];
/** Binary operators by precedence, loosest first. Each is a built-in function of two arguments. */
const OPERATORS: readonly (readonly string[])[] = [["=", "<"], ["::"], ["+", "-"], ["*"]];

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

function isLetter(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_";
}

function tokenize(source: string): Token[] {
  const tokens: Token[] = [];
  let at = 0;
  while (at < source.length) {
    const ch = source[at];
    let end = at + 1;
    if (isDigit(ch) || isLetter(ch)) {
      while (end < source.length && (isDigit(source[end]) || isLetter(source[end]))) end += 1;
      const text = source.slice(at, end);
      if (isDigit(ch) && !Array.from(text).every(isDigit)) throw new ParseError(`malformed number '${text}'`, at + 1);
      tokens.push({ kind: isDigit(ch) ? "int" : KEYWORDS.includes(text) ? "symbol" : "name", text, column: at + 1 });
    } else if (ch !== " ") {
      const symbol = SYMBOLS.find((candidate) => source.startsWith(candidate, at));
      if (symbol === undefined) throw new ParseError(`unexpected character '${ch}'`, at + 1);
      tokens.push({ kind: "symbol", text: symbol, column: at + 1 });
      end = at + symbol.length;
    }
    at = end;
  }
  tokens.push({ kind: "end", text: "end of input", column: source.length + 1 });
  return tokens;
}

function variable(name: string, column: number): Expr {
  return { kind: "var", name, column };
}

function apply(fn: Expr, arg: Expr): Expr {
  return { kind: "apply", fn, arg };
}

/** fun x y -> body is fun x -> fun y -> body. */
function lambdas(params: readonly string[], body: Expr): Expr {
  return params.reduceRight<Expr>((inner, param) => ({ kind: "lambda", param, body: inner }), body);
}

/** A recursive-descent parser for one expression. */
export class Parser {
  private readonly tokens: readonly Token[];
  private index = 0;

  constructor(source: string) {
    this.tokens = tokenize(source);
  }

  parse(): Expr {
    const expr = this.expression();
    if (this.peek().kind !== "end") throw this.unexpected("the end of the expression");
    return expr;
  }

  /** The current token; the last one is always the end marker, which is never consumed. */
  private peek(): Token {
    return this.tokens[this.index];
  }

  private advance(): Token {
    const token = this.peek();
    if (token.kind !== "end") this.index += 1;
    return token;
  }

  private unexpected(wanted: string): ParseError {
    const token = this.peek();
    return new ParseError(`expected ${wanted} but found ${token.kind === "end" ? token.text : `'${token.text}'`}`, token.column);
  }

  private accept(symbol: string): boolean {
    const token = this.peek();
    const found = token.kind === "symbol" && token.text === symbol;
    if (found) this.index += 1;
    return found;
  }

  private expect(symbol: string): void {
    if (!this.accept(symbol)) throw this.unexpected(`'${symbol}'`);
  }

  /** The names before the given symbol: the parameters of a fun or of a let. */
  private namesUntil(symbol: string, atLeast: number): string[] {
    const names: string[] = [];
    while (this.peek().kind === "name") names.push(this.advance().text);
    if (names.length < atLeast) throw this.unexpected("a name");
    this.expect(symbol);
    return names;
  }

  private expression(): Expr {
    if (this.accept("fun")) {
      const params = this.namesUntil("->", 1);
      return lambdas(params, this.expression());
    }
    if (this.accept("let")) {
      const recursive = this.accept("rec");
      // let f x y = e is let f = fun x y -> e.
      const [name, ...params] = this.namesUntil("=", 1);
      const value = lambdas(params, this.expression());
      this.expect("in");
      return { kind: "let", recursive, name, value, body: this.expression() };
    }
    if (this.accept("if")) {
      const test = this.expression();
      this.expect("then");
      const consequent = this.expression();
      this.expect("else");
      return { kind: "if", test, consequent, alternative: this.expression() };
    }
    return this.binary(0);
  }

  private binary(level: number): Expr {
    if (level === OPERATORS.length) return this.application();
    let left = this.binary(level + 1);
    for (;;) {
      const token = this.peek();
      if (token.kind !== "symbol" || !OPERATORS[level].includes(token.text)) return left;
      this.index += 1;
      // :: associates to the right, the other operators to the left.
      const right = this.binary(token.text === "::" ? level : level + 1);
      left = apply(apply(variable(token.text, token.column), left), right);
    }
  }

  /** Application by juxtaposition binds tightest: f x y is (f x) y. */
  private application(): Expr {
    let result = this.atom();
    for (;;) {
      const token = this.peek();
      const startsAtom = token.kind === "int" || token.kind === "name" || ["(", "[", "true", "false"].includes(token.text);
      if (!startsAtom) return result;
      result = apply(result, this.atom());
    }
  }

  private atom(): Expr {
    const token = this.peek();
    if (token.kind === "int" || token.kind === "name") {
      this.index += 1;
      return token.kind === "int" ? { kind: "int", value: Number(token.text) } : variable(token.text, token.column);
    }
    if (this.accept("true")) return { kind: "bool", value: true };
    if (this.accept("false")) return { kind: "bool", value: false };
    if (this.accept("(")) {
      const first = this.expression();
      const second = this.accept(",") ? this.expression() : undefined;
      this.expect(")");
      return second === undefined ? first : { kind: "pair", first, second };
    }
    if (this.accept("[")) {
      const items: Expr[] = [];
      while (!this.accept("]")) {
        if (items.length > 0) this.expect(";");
        items.push(this.expression());
      }
      // [a; b] is a :: b :: [].
      return items.reduceRight<Expr>((rest, item) => apply(apply(variable("::", token.column), item), rest), { kind: "nil" });
    }
    throw this.unexpected("an expression");
  }
}
