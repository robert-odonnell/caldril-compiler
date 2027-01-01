export interface Span {
  readonly start: number;
  readonly end: number;
}

export type Punctuation = "+" | "-" | "*" | "/" | "^" | "(" | ")" | "," | "=" | "<" | ">" | "==" | "?" | ":" | ";";

export type Token = Span & (
  | { readonly kind: "number"; readonly value: number }
  | { readonly kind: "name"; readonly text: string }
  | { readonly kind: "string"; readonly value: string }
  | { readonly kind: "punctuation"; readonly text: Punctuation }
  | { readonly kind: "end" }
);

export interface Diagnostic extends Span {
  readonly message: string;
}

function punctuation(c: string): Punctuation | undefined {
  switch (c) {
    case "+": case "-": case "*": case "/": case "^": case "(": case ")":
    case ",": case "=": case "<": case ">": case "?": case ":": case ";":
      return c;
    default: return undefined;
  }
}

const isDigit = (c: string) => c >= "0" && c <= "9";
const isLetter = (c: string) => /[A-Za-z_]/.test(c);

export function* tokenize(source: string, diagnostics: Diagnostic[]): Generator<Token, void> {
  let at = 0;
  const takeWhile = (test: (c: string) => boolean): string => {
    const start = at;
    while (at < source.length && test(source.charAt(at))) at++;
    return source.slice(start, at);
  };

  while (at < source.length) {
    const start = at;
    const c = source.charAt(at);
    if (c.trim() === "") {
      at++;
    } else if (isDigit(c)) {
      const text = takeWhile(d => isDigit(d) || d === ".");
      const value = Number(text);
      if (Number.isNaN(value)) diagnostics.push({ start, end: at, message: `'${text}' is not a number` });
      yield { kind: "number", value: Number.isNaN(value) ? 0 : value, start, end: at };
    } else if (isLetter(c)) {
      yield { kind: "name", text: takeWhile(d => isLetter(d) || isDigit(d)), start, end: at };
    } else if (c === '"') {
      at++;
      const value = takeWhile(d => d !== '"');
      if (at++ >= source.length) diagnostics.push({ start, end: source.length, message: "the string has no end" });
      yield { kind: "string", value, start, end: Math.min(at, source.length) };
    } else {
      const text = source.startsWith("==", at) ? "==" : punctuation(c);
      if (text === undefined) {
        at++;
        diagnostics.push({ start, end: at, message: `unexpected character '${c}'` });
      } else {
        at += text.length;
        yield { kind: "punctuation", text, start, end: at };
      }
    }
  }
  yield { kind: "end", start: at, end: at };
}
