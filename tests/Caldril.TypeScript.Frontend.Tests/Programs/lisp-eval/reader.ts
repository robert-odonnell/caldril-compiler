import { ReadError } from "./errors.ts";
import { FALSE, TRUE, list, num, str, sym } from "./values.ts";
import type { Value } from "./values.ts";

const DELIMITERS = " \t\r\n()'\";";
const ESCAPE_LETTERS = "nt\\\"";
const ESCAPE_VALUES = "\n\t\\\"";

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

/** An optional sign, digits and an optional fraction; undefined for anything else. */
function parseNumber(text: string): number | undefined {
  let digits = 0;
  let points = 0;
  for (let i = text[0] === "-" || text[0] === "+" ? 1 : 0; i < text.length; i++) {
    if (isDigit(text[i])) digits += 1;
    else if (text[i] === "." && points === 0 && digits > 0 && i + 1 < text.length) points += 1;
    else return undefined;
  }
  return digits > 0 ? Number(text) : undefined;
}

/** Reads S-expressions; an error names the line and column of the offending character. */
export class Reader {
  private readonly text: string;
  private pos = 0;

  constructor(text: string) {
    this.text = text;
  }

  /** Every top-level form of the text. */
  readAll(): Value[] {
    const forms: Value[] = [];
    for (this.skipBlanks(); this.pos < this.text.length; this.skipBlanks()) {
      forms.push(this.readForm());
    }
    return forms;
  }

  private peek(): string | undefined {
    return this.pos < this.text.length ? this.text[this.pos] : undefined;
  }

  private errorAt(offset: number, detail: string): ReadError {
    const before = this.text.slice(0, offset).split("\n");
    return new ReadError(detail, before.length, before[before.length - 1].length + 1);
  }

  private isDelimiterAt(index: number): boolean {
    return index >= this.text.length || DELIMITERS.includes(this.text[index]);
  }

  /** Skips white space and comments, which run from a semicolon to the end of the line. */
  private skipBlanks(): void {
    for (let ch = this.peek(); ch !== undefined; ch = this.peek()) {
      if (ch === ";") {
        while (this.pos < this.text.length && this.text[this.pos] !== "\n") this.pos += 1;
      } else if (ch === " " || ch === "\t" || ch === "\n" || ch === "\r") {
        this.pos += 1;
      } else {
        return;
      }
    }
  }

  private readForm(): Value {
    this.skipBlanks();
    const start = this.pos;
    const ch = this.peek();
    if (ch === undefined) throw this.errorAt(start, "unexpected end of input");
    if (ch === ")") throw this.errorAt(start, "unexpected ')'");
    if (ch === "\"") return this.readString();
    if (ch !== "(" && ch !== "'") return this.readAtom();
    this.pos += 1;
    if (ch === "'") return list([sym("quote"), this.readForm()]);
    const items: Value[] = [];
    for (this.skipBlanks(); this.peek() !== ")"; this.skipBlanks()) {
      if (this.pos >= this.text.length) throw this.errorAt(start, "'(' is never closed");
      items.push(this.readForm());
    }
    this.pos += 1;
    return list(items);
  }

  private readString(): Value {
    const start = this.pos;
    let value = "";
    for (this.pos += 1; this.peek() !== "\""; this.pos += 1) {
      const ch = this.peek();
      if (ch === undefined) throw this.errorAt(start, "string is never closed");
      if (ch !== "\\") {
        value += ch;
        continue;
      }
      this.pos += 1;
      const letter = this.peek();
      if (letter === undefined) throw this.errorAt(start, "string is never closed");
      const escape = ESCAPE_LETTERS.indexOf(letter);
      if (escape < 0) throw this.errorAt(this.pos, `unknown escape '\\${letter}'`);
      value += ESCAPE_VALUES[escape];
    }
    this.pos += 1;
    return str(value);
  }

  private readAtom(): Value {
    const start = this.pos;
    while (!this.isDelimiterAt(this.pos)) this.pos += 1;
    const text = this.text.slice(start, this.pos);
    if (text === "#t") return TRUE;
    if (text === "#f") return FALSE;
    const numeric = isDigit(text[0]) || (text.length > 1 && "+-.".includes(text[0]) && isDigit(text[1]));
    if (!numeric && !text.startsWith("#")) return sym(text);
    const value = numeric ? parseNumber(text) : undefined;
    if (value === undefined) throw this.errorAt(start, `malformed ${numeric ? "number" : "literal"} '${text}'`);
    return num(value);
  }
}
