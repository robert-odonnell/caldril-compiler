import { Ascii } from "./ascii.ts";
import { List } from "./list.ts";

const text = Ascii;

export type TokenKind = "identifier" | "keyword" | "integer" | "hex" | "float" | "string" | "punctuation" | "comment";

export interface Token {
  readonly kind: TokenKind;
  readonly text: string;
  readonly line: number;
  readonly column: number;
}

export class ScanError extends Error {
  readonly line: number;
  readonly column: number;

  constructor(line: number, column: number, message: string) {
    super(String(line) + ":" + String(column) + ": " + message);
    this.name = "ScanError";
    this.line = line;
    this.column = column;
  }
}

const KEYWORDS = new Set(["let", "fn", "if", "else", "while", "return", "true", "false"]);
const TWO_CHARACTER = new Set(["==", "!=", "<=", ">=", "->", "&&", "||", "+=", "-="]);

function code(ch: string): number {
  return ch.codePointAt(0) ?? 0;
}

// The classifiers take an ASCII code; anything outside ASCII is none of the classes.
function isAscii(ch: string): boolean {
  return code(ch) < 128;
}

export function isIdentifierStart(ch: string): boolean {
  return ch === "_" || (isAscii(ch) && text.isAsciiAlpha(code(ch)));
}

export function isIdentifierPart(ch: string): boolean {
  return ch === "_" || (isAscii(ch) && text.isAsciiAlnum(code(ch)));
}

function isDigit(ch: string): boolean {
  return isAscii(ch) && text.isAsciiDigit(code(ch));
}

function isHexDigit(ch: string): boolean {
  return isAscii(ch) && text.isAsciiHexDigit(code(ch));
}

function isSpace(ch: string): boolean {
  return isAscii(ch) && text.isAsciiWhitespace(code(ch));
}

export function scan(source: string): List<Token> {
  const tokens = new List<Token>();
  const chars = Array.from(source);
  let at = 0;
  let line = 1;
  let column = 1;

  const advance = (count: number): string => {
    let taken = "";
    for (let i = 0; i < count; i++) {
      const ch = chars[at++];
      taken += ch;
      if (ch === "\n") {
        line++;
        column = 1;
      } else {
        column++;
      }
    }
    return taken;
  };
  const takeWhile = (test: (ch: string) => boolean): string => {
    let end = at;
    while (end < chars.length && test(chars[end])) {
      end++;
    }
    return advance(end - at);
  };

  while (at < chars.length) {
    const ch = chars[at];
    const startLine = line;
    const startColumn = column;
    const push = (kind: TokenKind, value: string): void => {
      tokens.add({ kind, text: value, line: startLine, column: startColumn });
    };

    if (isSpace(ch)) {
      advance(1);
    } else if (ch === "#") {
      push("comment", takeWhile((c) => c !== "\n"));
    } else if (isIdentifierStart(ch)) {
      const word = takeWhile(isIdentifierPart);
      push(KEYWORDS.has(word) ? "keyword" : "identifier", word);
    } else if (ch === "0" && at + 1 < chars.length && (chars[at + 1] === "x" || chars[at + 1] === "X")) {
      const prefix = advance(2);
      const digits = takeWhile(isHexDigit);
      if (digits === "") {
        throw new ScanError(startLine, startColumn, "a hexadecimal literal needs digits");
      }
      push("hex", prefix + digits);
    } else if (isDigit(ch)) {
      let number = takeWhile(isDigit);
      let kind: TokenKind = "integer";
      if (at + 1 < chars.length && chars[at] === "." && isDigit(chars[at + 1])) {
        number += advance(1) + takeWhile(isDigit);
        kind = "float";
      }
      if (at < chars.length && isIdentifierStart(chars[at])) {
        throw new ScanError(line, column, "a number cannot be followed by '" + chars[at] + "'");
      }
      push(kind, number);
    } else if (ch === '"') {
      advance(1);
      const body = takeWhile((c) => c !== '"' && c !== "\n");
      if (at >= chars.length || chars[at] !== '"') {
        throw new ScanError(startLine, startColumn, "unterminated string");
      }
      advance(1);
      push("string", body);
    } else if (!isAscii(ch)) {
      throw new ScanError(line, column, "unexpected character U+" + code(ch).toString(16).toUpperCase().padStart(4, "0"));
    } else {
      const pair = at + 1 < chars.length ? ch + chars[at + 1] : ch;
      push("punctuation", advance(TWO_CHARACTER.has(pair) ? 2 : 1));
    }
  }
  return tokens;
}

export function hexValue(literal: string): number {
  let value = 0;
  for (const ch of literal.slice(2)) {
    const c = code(ch);
    const digit = text.isAsciiDigit(c) ? c - 48 : text.isAsciiUpper(c) ? c - 55 : c - 87;
    value = value * 16 + digit;
  }
  return value;
}
