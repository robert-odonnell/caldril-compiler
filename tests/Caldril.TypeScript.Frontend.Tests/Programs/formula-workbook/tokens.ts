export type TokenKind =
  "number" | "ident" | "op" | "lparen" | "rparen" | "comma" | "end";

export interface Token {
  kind: TokenKind;
  text: string;
  pos: number;
}

export class ParseError extends Error {
  readonly position: number;

  constructor(message: string, position: number) {
    super(message);
    this.name = "ParseError";
    this.position = position;
  }
}

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

function isLetter(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_";
}

export function tokenize(source: string): Token[] {
  const tokens: Token[] = [];
  let i = 0;
  while (i < source.length) {
    const ch = source[i];
    if (ch === " " || ch === "\t") {
      i++;
      continue;
    }
    if (isDigit(ch) || ch === ".") {
      const start = i;
      while (i < source.length && (isDigit(source[i]) || source[i] === ".")) {
        i++;
      }
      tokens.push({ kind: "number", text: source.slice(start, i), pos: start });
      continue;
    }
    if (isLetter(ch)) {
      const start = i;
      while (i < source.length && (isLetter(source[i]) || isDigit(source[i]))) {
        i++;
      }
      tokens.push({ kind: "ident", text: source.slice(start, i), pos: start });
      continue;
    }
    if ("+-*/^%".includes(ch)) {
      tokens.push({ kind: "op", text: ch, pos: i });
    } else if (ch === "(") {
      tokens.push({ kind: "lparen", text: ch, pos: i });
    } else if (ch === ")") {
      tokens.push({ kind: "rparen", text: ch, pos: i });
    } else if (ch === ",") {
      tokens.push({ kind: "comma", text: ch, pos: i });
    } else {
      throw new ParseError(`unexpected character '${ch}'`, i);
    }
    i++;
  }
  tokens.push({ kind: "end", text: "", pos: source.length });
  return tokens;
}
