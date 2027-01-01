import { Ascii } from "./ascii.ts";
import { List } from "./list.ts";

const ascii = Ascii;

export type CharClass = "upper" | "lower" | "digit" | "space" | "punctuation" | "other";

export const CHAR_CLASSES: readonly CharClass[] = ["upper", "lower", "digit", "space", "punctuation", "other"];

// The class of one character. The predicates take an ASCII code, so anything past ASCII is "other",
// as are the control characters that are not white space.
export function classOf(ch: string): CharClass {
  const code = ch.codePointAt(0) ?? 0;
  if (code > 127) {
    return "other";
  }
  if (ascii.isAsciiUpper(code)) {
    return "upper";
  }
  if (ascii.isAsciiLower(code)) {
    return "lower";
  }
  if (ascii.isAsciiDigit(code)) {
    return "digit";
  }
  if (ascii.isAsciiWhitespace(code)) {
    return "space";
  }
  return code > 32 && code < 127 ? "punctuation" : "other";
}

export function isLetter(ch: string): boolean {
  const code = ch.codePointAt(0) ?? 0;
  return code < 128 && ascii.isAsciiAlpha(code);
}

export function isUpper(ch: string): boolean {
  return classOf(ch) === "upper";
}

// How many characters of each class a text has, in the order of CHAR_CLASSES.
export function classCounts(text: string): Map<CharClass, number> {
  const counts = new Map<CharClass, number>();
  for (const name of CHAR_CLASSES) {
    counts.set(name, 0);
  }
  for (const ch of text) {
    const name = classOf(ch);
    counts.set(name, (counts.get(name) ?? 0) + 1);
  }
  return counts;
}

export type RunKind = "letters" | "digits" | "spaces" | "punctuation" | "other";

export const RUN_KINDS: readonly RunKind[] = ["letters", "digits", "spaces", "punctuation", "other"];

// A stretch of neighbouring characters of one kind. `start` counts characters from the text's start.
export interface Run {
  readonly kind: RunKind;
  readonly text: string;
  readonly start: number;
}

function runKindOf(ch: string): RunKind {
  const name = classOf(ch);
  switch (name) {
    case "upper":
    case "lower":
      return "letters";
    case "digit":
      return "digits";
    case "space":
      return "spaces";
    case "punctuation":
      return "punctuation";
    case "other":
      return "other";
    default: {
      const unreachable: never = name;
      return unreachable;
    }
  }
}

// Cuts a text into runs of letters, digits, spaces, punctuation and other characters.
export function runsOf(text: string): List<Run> {
  const runs = new List<Run>();
  let kind: RunKind = "other";
  let piece = "";
  let start = 0;
  let position = 0;
  for (const ch of text) {
    const next = runKindOf(ch);
    if (piece !== "" && next !== kind) {
      runs.add({ kind, text: piece, start });
      piece = "";
    }
    if (piece === "") {
      kind = next;
      start = position;
    }
    piece += ch;
    position++;
  }
  if (piece !== "") {
    runs.add({ kind, text: piece, start });
  }
  return runs;
}

export function toArray<T>(list: List<T>): T[] {
  const out: T[] = [];
  for (let i = 0; i < list.length(); i++) {
    out.push(list.get(i));
  }
  return out;
}
