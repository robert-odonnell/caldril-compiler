export type TokenType = "word" | "number" | "string" | "symbol" | "end";

export interface Token {
  readonly type: TokenType;
  readonly text: string;
  readonly position: number;
}

export class QueryError extends Error {
  readonly position: number;

  constructor(message: string, position: number) {
    super(message);
    this.name = "QueryError";
    this.position = position;
  }
}

const SYMBOLS = ["<=", ">=", "<>", "!=", "=", "<", ">", "(", ")", ",", "*"];

function isLetter(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_";
}

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

export function tokenize(query: string): Token[] {
  const tokens: Token[] = [];
  let at = 0;
  while (at < query.length) {
    const ch = query[at];
    if (ch === " " || ch === "\n" || ch === "\t") {
      at++;
      continue;
    }
    const start = at;
    if (isLetter(ch)) {
      while (at < query.length && (isLetter(query[at]) || isDigit(query[at]))) {
        at++;
      }
      tokens.push({ type: "word", text: query.slice(start, at), position: start });
    } else if (isDigit(ch) || (ch === "-" && at + 1 < query.length && isDigit(query[at + 1]))) {
      at++;
      while (at < query.length && (isDigit(query[at]) || query[at] === ".")) {
        at++;
      }
      tokens.push({ type: "number", text: query.slice(start, at), position: start });
    } else if (ch === "'") {
      at++;
      while (at < query.length && query[at] !== "'") {
        at++;
      }
      if (at >= query.length) {
        throw new QueryError("unterminated string", start);
      }
      tokens.push({ type: "string", text: query.slice(start + 1, at), position: start });
      at++;
    } else {
      const symbol = SYMBOLS.find((candidate) => query.startsWith(candidate, at));
      if (symbol === undefined) {
        throw new QueryError("unexpected character '" + ch + "'", at);
      }
      tokens.push({ type: "symbol", text: symbol, position: start });
      at += symbol.length;
    }
  }
  tokens.push({ type: "end", text: "", position: query.length });
  return tokens;
}
