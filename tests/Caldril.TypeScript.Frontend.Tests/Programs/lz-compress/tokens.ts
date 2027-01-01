/** A match reaches back at most WINDOW_SIZE bytes: its distance minus one fits in OFFSET_BITS. */
export const OFFSET_BITS = 8;
export const WINDOW_SIZE = 256;
/** A match copies MIN_MATCH to MAX_MATCH bytes: its length minus MIN_MATCH fits in LENGTH_BITS. */
export const LENGTH_BITS = 6;
export const MIN_MATCH = 3;
export const MAX_MATCH = 66;

export type Token =
  | { readonly kind: "literal"; readonly byte: number }
  | { readonly kind: "match"; readonly distance: number; readonly length: number };

/** The container cannot be decoded. Each subclass is one way of being corrupt. */
export class CorruptError extends Error {
  constructor(name: string, message: string) {
    super(message);
    this.name = name;
  }
}

export class BadHeaderError extends CorruptError {
  constructor(message: string) {
    super("BadHeaderError", message);
  }
}

export class TruncatedError extends CorruptError {
  constructor(message: string) {
    super("TruncatedError", message);
  }
}

/** A match that starts before the first byte of the output, or runs past its declared end. */
export class BadMatchError extends CorruptError {
  readonly position: number;
  readonly distance: number;

  constructor(position: number, distance: number, message: string) {
    super("BadMatchError", `match at output byte ${position} ${message}`);
    this.position = position;
    this.distance = distance;
  }
}

export class ChecksumError extends CorruptError {
  readonly expected: number;
  readonly actual: number;

  constructor(expected: number, actual: number) {
    super("ChecksumError", `Adler-32 is ${hex32(actual)}, the container says ${hex32(expected)}`);
    this.expected = expected;
    this.actual = actual;
  }
}

export function hex32(value: number): string {
  return value.toString(16).padStart(8, "0");
}

export interface TokenStats {
  readonly literals: number;
  readonly matches: number;
  /** The longest match, or undefined when there is none. */
  readonly longest: { readonly distance: number; readonly length: number } | undefined;
  /** Matches counted by length class, shortest class first. */
  readonly histogram: ReadonlyMap<string, number>;
}

/** Match lengths up to the number go into the class named beside it. */
const LENGTH_CLASSES: readonly (readonly [number, string])[] = [
  [3, "3"], [7, "4-7"], [15, "8-15"], [31, "16-31"], [66, "32-66"],
];

export function summarize(tokens: readonly Token[]): TokenStats {
  const histogram = new Map<string, number>();
  for (const lengthClass of LENGTH_CLASSES) histogram.set(lengthClass[1], 0);
  let literals = 0;
  let longest: { readonly distance: number; readonly length: number } | undefined;
  for (const token of tokens) {
    if (token.kind === "literal") {
      literals += 1;
      continue;
    }
    const lengthClass = LENGTH_CLASSES.find(([upTo]) => token.length <= upTo);
    const label = lengthClass === undefined ? "longer" : lengthClass[1];
    histogram.set(label, (histogram.get(label) ?? 0) + 1);
    if (longest === undefined || token.length > longest.length) longest = { distance: token.distance, length: token.length };
  }
  return { literals, matches: tokens.length - literals, longest, histogram };
}

/** Literals as characters and matches as <distance,length>: for small examples of printable text. */
export function describe(tokens: readonly Token[]): string {
  return tokens
    .map((token) => (token.kind === "literal" ? String.fromCodePoint(token.byte) : `<${token.distance},${token.length}>`))
    .join("");
}
