/** An error in the source text, with the line it was found on. */
export class AsmError extends Error {
  readonly line: number;

  constructor(line: number, message: string) {
    super(message);
    this.name = "AsmError";
    this.line = line;
  }
}

export type Token =
  | { readonly kind: "name"; readonly text: string }
  | { readonly kind: "number"; readonly value: number }
  | { readonly kind: "string"; readonly text: string }
  | { readonly kind: "punct"; readonly text: string };

const PUNCTUATION = "#,:()+-*/";

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

function isHexDigit(ch: string): boolean {
  return isDigit(ch) || (ch >= "a" && ch <= "f") || (ch >= "A" && ch <= "F");
}

/** Letters, digits, underscore and the dot that starts a directive. */
function isNameChar(ch: string): boolean {
  return isDigit(ch) || (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_" || ch === ".";
}

/** Splits one source line into tokens. A semicolon starts a comment. */
export function tokenize(line: string, lineNumber: number): Token[] {
  const tokens: Token[] = [];
  let at = 0;
  while (at < line.length && line[at] !== ";") {
    const ch = line[at];
    let end = at + 1;
    if (ch === "\"") {
      end = line.indexOf("\"", at + 1) + 1;
      if (end === 0) throw new AsmError(lineNumber, "unterminated string");
      tokens.push({ kind: "string", text: line.slice(at + 1, end - 1) });
    } else if (PUNCTUATION.includes(ch)) {
      tokens.push({ kind: "punct", text: ch });
    } else if (isNameChar(ch) || ch === "$") {
      while (end < line.length && isNameChar(line[end])) end += 1;
      const text = line.slice(at, end);
      if (ch === "$" || isDigit(ch)) {
        // $1F is hexadecimal, 31 is decimal.
        const digits = ch === "$" ? text.slice(1) : text;
        const valid = digits.length > 0 && Array.from(digits).every(ch === "$" ? isHexDigit : isDigit);
        if (!valid) throw new AsmError(lineNumber, `malformed number '${text}'`);
        tokens.push({ kind: "number", value: parseInt(digits, ch === "$" ? 16 : 10) });
      } else {
        tokens.push({ kind: "name", text });
      }
    } else if (ch !== " " && ch !== "\t") {
      throw new AsmError(lineNumber, `unexpected character '${ch}'`);
    }
    at = end;
  }
  return tokens;
}
