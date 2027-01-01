import { analyze } from "./text.ts";

export interface PhraseTerm {
  readonly term: string;
  /** Distance in words from the first term of the phrase. */
  readonly offset: number;
}

export type Query =
  | { readonly kind: "term"; readonly term: string }
  | { readonly kind: "prefix"; readonly prefix: string }
  | { readonly kind: "phrase"; readonly terms: readonly PhraseTerm[] }
  | { readonly kind: "and"; readonly operands: readonly Query[] }
  | { readonly kind: "or"; readonly operands: readonly Query[] }
  | { readonly kind: "not"; readonly operand: Query };

export class QueryError extends Error {
  readonly query: string;
  /** 0-based offset in the query text. */
  readonly position: number;

  constructor(query: string, position: number, message: string) {
    super(message);
    this.name = "QueryError";
    this.query = query;
    this.position = position;
  }
}

type LexemeKind = "word" | "prefix" | "phrase" | "open" | "close" | "and" | "or" | "not" | "end";

interface Lexeme {
  readonly kind: LexemeKind;
  readonly text: string;
  readonly position: number;
}

function isWordChar(c: string): boolean {
  return (c >= "a" && c <= "z") || (c >= "A" && c <= "Z") || (c >= "0" && c <= "9");
}

function lex(source: string): Lexeme[] {
  const lexemes: Lexeme[] = [];
  let i = 0;
  while (i < source.length) {
    const c = source[i];
    const start = i;
    if (c === " ") {
      i++;
    } else if (c === "(" || c === ")") {
      lexemes.push({ kind: c === "(" ? "open" : "close", text: c, position: start });
      i++;
    } else if (c === '"') {
      const close = source.indexOf('"', start + 1);
      if (close < 0) {
        throw new QueryError(source, start, "the phrase is never closed");
      }
      lexemes.push({ kind: "phrase", text: source.slice(start + 1, close), position: start });
      i = close + 1;
    } else if (isWordChar(c)) {
      while (i < source.length && isWordChar(source[i])) {
        i++;
      }
      const text = source.slice(start, i);
      if (i < source.length && source[i] === "*") {
        i++;
        lexemes.push({ kind: "prefix", text, position: start });
      } else if (text === "AND" || text === "OR" || text === "NOT") {
        lexemes.push({ kind: text === "AND" ? "and" : text === "OR" ? "or" : "not", text, position: start });
      } else {
        lexemes.push({ kind: "word", text, position: start });
      }
    } else {
      throw new QueryError(source, start, `unexpected character '${c}'`);
    }
  }
  lexemes.push({ kind: "end", text: "", position: source.length });
  return lexemes;
}

/**
 * query := or;  or := and ("OR" and)*;  and := unary (["AND"] unary)*;
 * unary := "NOT" unary | "(" or ")" | word | prefix* | "a phrase"
 */
class Parser {
  private readonly source: string;
  private readonly lexemes: readonly Lexeme[];
  private index = 0;

  constructor(source: string) {
    this.source = source;
    this.lexemes = lex(source);
  }

  parse(): Query {
    const query = this.or();
    const rest = this.peek();
    if (rest.kind !== "end") {
      throw this.error(rest, rest.kind === "close" ? "')' without a matching '('" : `unexpected '${rest.text}'`);
    }
    return query;
  }

  /** The current lexeme; the last one is always "end", and nothing advances past it. */
  private peek(): Lexeme {
    return this.lexemes[this.index];
  }

  private take(): Lexeme {
    const lexeme = this.lexemes[this.index];
    if (lexeme.kind !== "end") {
      this.index++;
    }
    return lexeme;
  }

  private error(at: Lexeme, message: string): QueryError {
    return new QueryError(this.source, at.position, message);
  }

  private or(): Query {
    const operands = [this.and()];
    while (this.peek().kind === "or") {
      this.take();
      operands.push(this.and());
    }
    return operands.length === 1 ? operands[0] : { kind: "or", operands };
  }

  private and(): Query {
    const operands = [this.unary()];
    while (true) {
      const next = this.peek().kind;
      if (next === "and") {
        this.take();
      } else if (next === "or" || next === "close" || next === "end") {
        break;
      }
      operands.push(this.unary());
    }
    return operands.length === 1 ? operands[0] : { kind: "and", operands };
  }

  private unary(): Query {
    const lexeme = this.take();
    switch (lexeme.kind) {
      case "not":
        return { kind: "not", operand: this.unary() };
      case "open": {
        const inner = this.or();
        const close = this.take();
        if (close.kind !== "close") {
          throw this.error(lexeme, "'(' is never closed");
        }
        return inner;
      }
      case "prefix":
        return { kind: "prefix", prefix: lexeme.text.toLowerCase() };
      case "word":
      case "phrase": {
        const tokens = analyze(lexeme.text);
        if (tokens.length === 0) {
          throw this.error(lexeme, lexeme.kind === "word" ? `'${lexeme.text}' is a stop word` : "the phrase has no searchable words");
        }
        if (tokens.length === 1) {
          return { kind: "term", term: tokens[0].term };
        }
        const first = tokens[0].position;
        return { kind: "phrase", terms: tokens.map((token) => ({ term: token.term, offset: token.position - first })) };
      }
      case "and":
      case "or":
        throw this.error(lexeme, `${lexeme.text} needs an operand before it`);
      case "close":
        throw this.error(lexeme, "expected a term before ')'");
      case "end":
        throw this.error(lexeme, "expected a term at the end of the query");
      default: {
        const unreachable: never = lexeme.kind;
        return unreachable;
      }
    }
  }
}

export function parseQuery(source: string): Query {
  return new Parser(source).parse();
}

/** The query as a tree in prefix notation: (AND storm (OR fog light*)). */
export function formatQuery(query: Query): string {
  switch (query.kind) {
    case "term":
      return query.term;
    case "prefix":
      return `${query.prefix}*`;
    case "phrase":
      // A skipped stop word shows as an underscore: "wreck _ _ reef".
      return `"${query.terms.map((part, i) => "_ ".repeat(i === 0 ? 0 : part.offset - query.terms[i - 1].offset - 1) + part.term).join(" ")}"`;
    case "and":
      return `(AND ${query.operands.map(formatQuery).join(" ")})`;
    case "or":
      return `(OR ${query.operands.map(formatQuery).join(" ")})`;
    case "not":
      return `(NOT ${formatQuery(query.operand)})`;
    default: {
      const unreachable: never = query;
      return unreachable;
    }
  }
}
