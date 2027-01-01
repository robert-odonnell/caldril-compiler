import { Ascii } from "./ascii.ts";

const ascii = Ascii;

// A character the audit does not accept, with its position counted from 0.
export class InputError extends Error {
  readonly position: number;

  constructor(position: number, message: string) {
    super(message);
    this.name = "InputError";
    this.position = position;
  }
}

export class NonAsciiError extends InputError {
  readonly codePoint: number;

  constructor(position: number, codePoint: number) {
    super(position, `U+${codePoint.toString(16).toUpperCase().padStart(4, "0")} at position ${position} is not an ASCII character`);
    this.name = "NonAscii";
    this.codePoint = codePoint;
  }
}

export class ControlCharacterError extends InputError {
  readonly code: number;

  constructor(position: number, code: number) {
    super(position, `control character ${code} at position ${position}`);
    this.name = "ControlCharacter";
    this.code = code;
  }
}

// The code points of a text of printable ASCII characters (space to tilde).
export function asciiCodes(input: string): number[] {
  const codes: number[] = [];
  for (const ch of input) {
    const code = ch.codePointAt(0) ?? 0;
    if (code > 127) {
      throw new NonAsciiError(codes.length, code);
    }
    if (code < 32 || code === 127) {
      throw new ControlCharacterError(codes.length, code);
    }
    codes.push(code);
  }
  return codes;
}

export type CharClass = "lower-case letters" | "upper-case letters" | "digits" | "symbols";

export const CLASSES: readonly CharClass[] = ["lower-case letters", "upper-case letters", "digits", "symbols"];

export function classify(code: number): CharClass {
  if (ascii.isAsciiLower(code)) {
    return "lower-case letters";
  }
  if (ascii.isAsciiUpper(code)) {
    return "upper-case letters";
  }
  return ascii.isAsciiDigit(code) ? "digits" : "symbols";
}

// How many characters a class offers: the space counts with the 32 punctuation marks.
export function classSize(kind: CharClass): number {
  switch (kind) {
    case "lower-case letters":
    case "upper-case letters":
      return 26;
    case "digits":
      return 10;
    case "symbols":
      return 33;
    default: {
      const unreachable: never = kind;
      return unreachable;
    }
  }
}

// What a text is made of: how many characters of each class, and how many different ones.
export class CharProfile {
  readonly length: number;
  readonly distinct: number;
  // True for a text of at least eight hex digits, with letters of one case and digits.
  readonly hexOnly: boolean;
  private readonly counts = new Map<CharClass, number>();

  constructor(codes: readonly number[]) {
    this.length = codes.length;
    this.distinct = new Set(codes).size;
    for (const code of codes) {
      const kind = classify(code);
      this.counts.set(kind, (this.counts.get(kind) ?? 0) + 1);
    }
    const [lower, upper] = [this.count("lower-case letters"), this.count("upper-case letters")];
    const mixed = lower + upper > 0 && this.count("digits") > 0 && (lower === 0 || upper === 0);
    this.hexOnly = codes.length >= 8 && mixed && codes.every((code) => ascii.isAsciiHexDigit(code));
  }

  count(kind: CharClass): number {
    return this.counts.get(kind) ?? 0;
  }

  get classes(): CharClass[] {
    return CLASSES.filter((kind) => this.count(kind) > 0);
  }

  // The size of the alphabet the text appears to be drawn from.
  get pool(): number {
    if (this.hexOnly) {
      return 16;
    }
    return this.classes.reduce((sum, kind) => sum + classSize(kind), 0);
  }

  get bitsPerCharacter(): number {
    return this.pool === 0 ? 0 : Math.log2(this.pool);
  }
}
