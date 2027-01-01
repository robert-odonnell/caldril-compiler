export type TokenKind = "number" | "name" | "operator" | "lparen" | "rparen" | "comma" | "end";

export interface Token {
  readonly kind: TokenKind;
  readonly text: string;
  readonly column: number;
}

export class SyntaxError2 extends Error {
  readonly column: number;

  constructor(column: number, message: string) {
    super(message);
    this.name = "SyntaxError";
    this.column = column;
  }
}

const OPERATOR_CHARACTERS = "+-*/%^!<>=&|?:";
const TWO_CHARACTER_OPERATORS = ["<=", ">=", "==", "!=", "&&", "||"];

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

function isLetter(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_";
}

export function tokenize(source: string): Token[] {
  const tokens: Token[] = [];
  let position = 0;
  while (position < source.length) {
    const ch = source[position];
    const column = position + 1;
    if (ch === " " || ch === "\t") {
      position++;
    } else if (isDigit(ch) || (ch === "." && position + 1 < source.length && isDigit(source[position + 1]))) {
      const start = position;
      let seenPoint = false;
      while (position < source.length) {
        const c = source[position];
        if (c === ".") {
          if (seenPoint) {
            throw new SyntaxError2(position + 1, "a number has one decimal point");
          }
          seenPoint = true;
        } else if (!isDigit(c)) {
          break;
        }
        position++;
      }
      tokens.push({ kind: "number", text: source.slice(start, position), column });
    } else if (isLetter(ch)) {
      const start = position;
      while (position < source.length && (isLetter(source[position]) || isDigit(source[position]))) {
        position++;
      }
      tokens.push({ kind: "name", text: source.slice(start, position), column });
    } else if (ch === "(") {
      tokens.push({ kind: "lparen", text: ch, column });
      position++;
    } else if (ch === ")") {
      tokens.push({ kind: "rparen", text: ch, column });
      position++;
    } else if (ch === ",") {
      tokens.push({ kind: "comma", text: ch, column });
      position++;
    } else if (OPERATOR_CHARACTERS.includes(ch)) {
      const pair = source.slice(position, position + 2);
      if (TWO_CHARACTER_OPERATORS.includes(pair)) {
        tokens.push({ kind: "operator", text: pair, column });
        position += 2;
      } else if (ch === "=" || ch === "&" || ch === "|") {
        throw new SyntaxError2(column, "unexpected '" + ch + "'");
      } else {
        tokens.push({ kind: "operator", text: ch, column });
        position++;
      }
    } else {
      throw new SyntaxError2(column, "unexpected character '" + ch + "'");
    }
  }
  tokens.push({ kind: "end", text: "", column: source.length + 1 });
  return tokens;
}
