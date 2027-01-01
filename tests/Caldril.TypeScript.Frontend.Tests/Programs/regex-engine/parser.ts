import { RegexSyntaxError, normalizeRanges } from "./ast.ts";
import type { CharRange, RegexNode } from "./ast.ts";

const MAX_REPEAT = 64;
const DIGITS: readonly CharRange[] = [{ lo: 48, hi: 57 }];
const WORD: readonly CharRange[] = [{ lo: 48, hi: 57 }, { lo: 65, hi: 90 }, { lo: 95, hi: 95 }, { lo: 97, hi: 122 }];
const SPACE: readonly CharRange[] = [{ lo: 9, hi: 10 }, { lo: 13, hi: 13 }, { lo: 32, hi: 32 }];

function codeOf(ch: string): number {
  return ch.codePointAt(0) ?? 0;
}

function isDigit(ch: string): boolean {
  return ch >= "0" && ch <= "9";
}

function isLetter(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z");
}

function classEscape(ch: string): readonly CharRange[] | undefined {
  switch (ch) {
    case "d":
      return DIGITS;
    case "w":
      return WORD;
    case "s":
      return SPACE;
    default:
      return undefined;
  }
}

class Parser {
  private readonly text: string;
  private pos = 0;
  private groups = 0;

  constructor(text: string) {
    this.text = text;
  }

  parse(): RegexNode {
    const node = this.alternation();
    if (this.pos < this.text.length) {
      throw new RegexSyntaxError("unmatched ')'", this.pos);
    }
    return node;
  }

  private peek(): string {
    return this.pos < this.text.length ? this.text[this.pos] : "";
  }

  private alternation(): RegexNode {
    const options: RegexNode[] = [this.sequence()];
    while (this.peek() === "|") {
      this.pos++;
      options.push(this.sequence());
    }
    return options.length === 1 ? options[0] : { kind: "alt", options };
  }

  private sequence(): RegexNode {
    const parts: RegexNode[] = [];
    while (this.pos < this.text.length && this.peek() !== "|" && this.peek() !== ")") {
      parts.push(this.quantified());
    }
    if (parts.length === 0) {
      return { kind: "empty" };
    }
    return parts.length === 1 ? parts[0] : { kind: "concat", parts };
  }

  private quantified(): RegexNode {
    let node = this.atom();
    for (;;) {
      const ch = this.peek();
      if (ch !== "*" && ch !== "+" && ch !== "?" && ch !== "{") {
        return node;
      }
      if (node.kind === "anchor") {
        throw new RegexSyntaxError("an anchor cannot be repeated", this.pos);
      }
      if (ch === "{") {
        node = this.counted(node);
        continue;
      }
      this.pos++;
      if (ch === "*") {
        node = { kind: "star", inner: node };
      } else if (ch === "+") {
        node = { kind: "plus", inner: node };
      } else {
        node = { kind: "optional", inner: node };
      }
    }
  }

  private counted(inner: RegexNode): RegexNode {
    const open = this.pos;
    this.pos++;
    const min = this.integer();
    if (min === undefined) {
      throw new RegexSyntaxError("expected a repetition count", this.pos);
    }
    let max: number | undefined = min;
    if (this.peek() === ",") {
      this.pos++;
      max = this.integer();
    }
    if (this.peek() !== "}") {
      throw new RegexSyntaxError("expected '}'", this.pos);
    }
    this.pos++;
    if (max !== undefined && max < min) {
      throw new RegexSyntaxError(`repetition bounds {${min},${max}} are out of order`, open);
    }
    if (min > MAX_REPEAT || (max !== undefined && max > MAX_REPEAT)) {
      throw new RegexSyntaxError(`repetition count exceeds ${MAX_REPEAT}`, open);
    }
    return { kind: "repeat", inner, min, max };
  }

  private integer(): number | undefined {
    const start = this.pos;
    while (isDigit(this.peek())) {
      this.pos++;
    }
    return this.pos === start ? undefined : parseInt(this.text.slice(start, this.pos), 10);
  }

  private atom(): RegexNode {
    const start = this.pos;
    const ch = this.peek();
    this.pos++;
    switch (ch) {
      case "(": {
        this.groups++;
        const index = this.groups;
        const inner = this.alternation();
        if (this.peek() !== ")") {
          throw new RegexSyntaxError("missing ')'", start);
        }
        this.pos++;
        return { kind: "group", index, inner };
      }
      case "[":
        return this.charClass(start);
      case ".":
        return { kind: "any" };
      case "^":
        return { kind: "anchor", at: "start" };
      case "$":
        return { kind: "anchor", at: "end" };
      case "*":
      case "+":
      case "?":
      case "{":
        throw new RegexSyntaxError(`nothing to repeat before '${ch}'`, start);
      case "\\": {
        const escaped = this.escape();
        const ranges = classEscape(escaped);
        if (ranges !== undefined) {
          return { kind: "class", negated: false, ranges };
        }
        return { kind: "literal", cp: this.literalEscape(escaped, start) };
      }
      default:
        return { kind: "literal", cp: codeOf(ch) };
    }
  }

  /** Consumes the character after a backslash and returns it. */
  private escape(): string {
    if (this.pos >= this.text.length) {
      throw new RegexSyntaxError("pattern ends with a backslash", this.pos - 1);
    }
    const ch = this.text[this.pos];
    this.pos++;
    return ch;
  }

  private literalEscape(ch: string, offset: number): number {
    if (ch === "n") {
      return 10;
    }
    if (ch === "t") {
      return 9;
    }
    if (isLetter(ch) || isDigit(ch)) {
      throw new RegexSyntaxError(`unknown escape '\\${ch}'`, offset);
    }
    return codeOf(ch);
  }

  private charClass(open: number): RegexNode {
    let negated = false;
    if (this.peek() === "^") {
      negated = true;
      this.pos++;
    }
    const ranges: CharRange[] = [];
    while (this.peek() !== "]") {
      if (this.pos >= this.text.length) {
        throw new RegexSyntaxError("unterminated character class", open);
      }
      const itemStart = this.pos;
      const lo = this.classChar(ranges);
      if (lo === undefined) {
        continue;
      }
      let hi = lo;
      if (this.peek() === "-" && this.pos + 1 < this.text.length && this.text[this.pos + 1] !== "]") {
        this.pos++;
        const end = this.classChar(ranges);
        if (end === undefined) {
          throw new RegexSyntaxError("a class escape cannot end a range", itemStart);
        }
        if (end < lo) {
          throw new RegexSyntaxError("character range is out of order", itemStart);
        }
        hi = end;
      }
      ranges.push({ lo, hi });
    }
    this.pos++;
    if (ranges.length === 0) {
      throw new RegexSyntaxError("empty character class", open);
    }
    return { kind: "class", negated, ranges: normalizeRanges(ranges) };
  }

  /** Reads one class member. A set escape such as \d adds its ranges and gives no single character. */
  private classChar(ranges: CharRange[]): number | undefined {
    const start = this.pos;
    const ch = this.text[this.pos];
    this.pos++;
    if (ch !== "\\") {
      return codeOf(ch);
    }
    const escaped = this.escape();
    const set = classEscape(escaped);
    if (set !== undefined) {
      ranges.push(...set);
      return undefined;
    }
    return this.literalEscape(escaped, start);
  }
}

export function parseRegex(pattern: string): RegexNode {
  return new Parser(pattern).parse();
}
