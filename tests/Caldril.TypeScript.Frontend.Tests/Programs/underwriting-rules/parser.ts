import { RuleError, type Action, type CompareOp, type Condition, type FactValue, type Position, type RuleDef } from "./ast.ts";

type TokenKind = "word" | "number" | "string" | "symbol" | "end";

interface Token {
  readonly kind: TokenKind;
  readonly text: string;
  readonly at: Position;
}

const SYMBOLS: ReadonlyArray<string> = ["<=", ">=", "!=", "<", ">", "=", ":", "(", ")", "%"];
const COMPARE_OPS: ReadonlyArray<CompareOp> = ["<", "<=", ">", ">=", "=", "!="];
const RESERVED: ReadonlyArray<string> = ["rule", "priority", "group", "when", "then", "and", "or", "not", "stop"];

const isLetter = (ch: string): boolean => (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z");
const isDigit = (ch: string): boolean => ch >= "0" && ch <= "9";

/** Splits rule text into tokens. `#` starts a comment that runs to the end of its line. */
export function tokenize(source: string): Token[] {
  const tokens: Token[] = [];
  let index = 0;
  let line = 1;
  let lineStart = 0;
  const charAt = (position: number): string => (position < source.length ? source.charAt(position) : "");
  const runWhile = (from: number, accept: (ch: string) => boolean): number => {
    let end = from;
    while (end < source.length && accept(source.charAt(end))) {
      end++;
    }
    return end;
  };
  while (index < source.length) {
    const ch = source.charAt(index);
    const at: Position = { line, column: index - lineStart + 1 };
    if (ch === " " || ch === "\t" || ch === "\n") {
      index++;
      if (ch === "\n") {
        line++;
        lineStart = index;
      }
    } else if (ch === "#") {
      index = runWhile(index, (c) => c !== "\n");
    } else if (isLetter(ch)) {
      const end = runWhile(index, (c) => isLetter(c) || isDigit(c) || c === "-" || c === "_" || c === ".");
      tokens.push({ kind: "word", text: source.slice(index, end), at });
      index = end;
    } else if (isDigit(ch)) {
      let end = runWhile(index, isDigit);
      if (charAt(end) === "." && isDigit(charAt(end + 1))) {
        end = runWhile(end + 1, isDigit);
      }
      tokens.push({ kind: "number", text: source.slice(index, end), at });
      index = end;
    } else if (ch === '"') {
      const end = runWhile(index + 1, (c) => c !== '"' && c !== "\n");
      if (charAt(end) !== '"') {
        throw new RuleError("syntax", "the string is not closed on its line", at);
      }
      tokens.push({ kind: "string", text: source.slice(index + 1, end), at });
      index = end + 1;
    } else {
      const symbol = SYMBOLS.find((candidate) => source.startsWith(candidate, index));
      if (symbol === undefined) {
        throw new RuleError("syntax", `unexpected character '${ch}'`, at);
      }
      tokens.push({ kind: "symbol", text: symbol, at });
      index += symbol.length;
    }
  }
  tokens.push({ kind: "end", text: "", at: { line, column: index - lineStart + 1 } });
  return tokens;
}

function describe(token: Token): string {
  return token.kind === "end" ? "the end of the text" : token.kind === "string" ? `"${token.text}"` : `'${token.text}'`;
}

class Parser {
  private readonly tokens: ReadonlyArray<Token>;
  private index = 0;

  constructor(tokens: ReadonlyArray<Token>) {
    this.tokens = tokens;
  }

  rules(): RuleDef[] {
    const rules: RuleDef[] = [];
    while (this.peek().kind !== "end") {
      rules.push(this.rule());
    }
    return rules;
  }

  private peek(): Token {
    const token = this.tokens.at(Math.min(this.index, this.tokens.length - 1));
    if (token === undefined) throw new Error("Missing end token");
    return token;
  }

  /** Consumes the next token when it is this word or symbol. */
  private accept(text: string): boolean {
    const token = this.peek();
    const found = (token.kind === "word" || token.kind === "symbol") && token.text === text;
    this.index += found ? 1 : 0;
    return found;
  }

  private expect(text: string): void {
    if (!this.accept(text)) {
      this.fail(`'${text}'`);
    }
  }

  /** Consumes a token of the given kind and returns it. Reserved words are never names. */
  private take(kind: TokenKind, what: string): Token {
    const token = this.peek();
    if (token.kind !== kind || (kind === "word" && RESERVED.includes(token.text))) {
      this.fail(what);
    }
    this.index++;
    return token;
  }

  private fail(expected: string): never {
    const token = this.peek();
    throw new RuleError("syntax", `expected ${expected} but found ${describe(token)}`, token.at);
  }

  private rule(): RuleDef {
    const at = this.peek().at;
    this.expect("rule");
    const name = this.take("word", "a rule name").text;
    this.expect("priority");
    const priority = Number(this.take("number", "a priority").text);
    const group = this.accept("group") ? this.take("word", "a group name").text : undefined;
    this.expect(":");
    this.expect("when");
    const when = this.disjunction();
    this.expect("then");
    const action = this.action();
    return { name, priority, group, when, action, stop: this.accept("stop"), at };
  }

  /** `or` binds loosest, then `and`, then `not`. */
  private disjunction(): Condition {
    return this.chain("or", () => this.chain("and", () => this.negation()));
  }

  private chain(word: "and" | "or", operand: () => Condition): Condition {
    let left = operand();
    while (this.accept(word)) {
      const right = operand();
      if (word === "and") {
        left = { kind: "and", left, right };
      } else {
        left = { kind: "or", left, right };
      }
    }
    return left;
  }

  private negation(): Condition {
    if (this.accept("not")) {
      return { kind: "not", operand: this.negation() };
    }
    if (this.accept("(")) {
      const inner = this.disjunction();
      this.expect(")");
      return inner;
    }
    const name = this.take("word", "a fact name");
    const next = this.peek();
    const op = COMPARE_OPS.find((candidate) => next.kind === "symbol" && candidate === next.text);
    if (op === undefined) {
      return { kind: "flag", fact: name.text, at: name.at };
    }
    this.index++;
    return { kind: "compare", fact: name.text, op, value: this.literal(), at: name.at };
  }

  private literal(): FactValue {
    const token = this.peek();
    if (token.kind === "word" && (token.text === "true" || token.text === "false")) {
      this.index++;
      return token.text === "true";
    }
    if (token.kind === "string") {
      this.index++;
      return token.text;
    }
    return Number(this.take("number", "a number, a string, true or false").text);
  }

  private action(): Action {
    const verb = this.take("word", "an action");
    switch (verb.text) {
      case "surcharge":
      case "discount": {
        const basisPoints = Math.round(Number(this.take("number", "a percentage").text) * 100);
        this.expect("%");
        if (verb.text === "surcharge") {
          return { kind: "surcharge", basisPoints };
        }
        return { kind: "discount", basisPoints };
      }
      case "refer":
        return { kind: "refer", reason: this.take("string", "a reason in quotes").text };
      case "decline":
        return { kind: "decline", reason: this.take("string", "a reason in quotes").text };
      default:
        throw new RuleError("syntax", `unknown action '${verb.text}'`, verb.at);
    }
  }
}

export function parseRules(source: string): RuleDef[] {
  return new Parser(tokenize(source)).rules();
}
