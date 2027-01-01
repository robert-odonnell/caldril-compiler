import { Ascii } from "./ascii.ts";
import type { CharProfile } from "./chars.ts";

const ascii = Ascii;

// A stretch of a password that follows a pattern an attacker tries early.
export type Match =
  | { readonly kind: "sequence"; readonly start: number; readonly length: number; readonly direction: "ascending" | "descending"; readonly digits: boolean }
  | { readonly kind: "repeat"; readonly start: number; readonly length: number }
  | { readonly kind: "keyboard"; readonly start: number; readonly length: number; readonly row: string }
  | { readonly kind: "word"; readonly start: number; readonly length: number; readonly word: string; readonly substitutions: number };

const KEYBOARD_ROWS = ["qwertyuiop", "asdfghjkl", "zxcvbnm"];

// Digits and marks that stand in for letters, and the letter each one is read as.
const SUBSTITUTIONS: readonly (readonly [string, string])[] = [
  ["0", "o"], ["1", "i"], ["3", "e"], ["4", "a"], ["5", "s"], ["7", "t"], ["@", "a"], ["$", "s"], ["!", "i"],
];

function sameKind(a: number, b: number): boolean {
  return (ascii.isAsciiLower(a) && ascii.isAsciiLower(b)) || (ascii.isAsciiDigit(a) && ascii.isAsciiDigit(b));
}

// Runs of at least three letters or digits that go up or down by one: "abc", "9876".
function sequences(codes: readonly number[]): Match[] {
  const found: Match[] = [];
  let start = 0;
  while (start < codes.length) {
    let longest = 1;
    let step = 1;
    for (const direction of [1, -1]) {
      let end = start;
      while (end + 1 < codes.length) {
        const current = codes.at(end);
        const next = codes.at(end + 1);
        if (current === undefined || next === undefined || next - current !== direction || !sameKind(current, next)) break;
        end++;
      }
      if (end - start + 1 > longest) {
        longest = end - start + 1;
        step = direction;
      }
    }
    if (longest >= 3) {
      const first = codes.at(start);
      if (first === undefined) throw new Error("Missing sequence");
      const digits = ascii.isAsciiDigit(first);
      found.push({ kind: "sequence", start, length: longest, direction: step === 1 ? "ascending" : "descending", digits });
      start += longest;
    } else {
      start++;
    }
  }
  return found;
}

// Runs of at least three of the same character.
function repeats(codes: readonly number[]): Match[] {
  const found: Match[] = [];
  let start = 0;
  while (start < codes.length) {
    let end = start;
    while (end + 1 < codes.length && codes[end + 1] === codes[start]) {
      end++;
    }
    if (end - start >= 2) {
      found.push({ kind: "repeat", start, length: end - start + 1 });
    }
    start = end + 1;
  }
  return found;
}

// Runs of at least four neighbouring keys of one letter row, in either direction.
function keyboardRuns(lower: string): Match[] {
  const lines: [string, string][] = [];
  for (const row of KEYBOARD_ROWS) {
    lines.push([row, row], [row, [...row].reverse().join("")]);
  }
  const found: Match[] = [];
  let start = 0;
  while (start < lower.length) {
    let longest = 0;
    let onRow = "";
    for (const [row, line] of lines) {
      let length = 0;
      while (start + length < lower.length && line.includes(lower.slice(start, start + length + 1))) {
        length++;
      }
      if (length > longest) {
        longest = length;
        onRow = row;
      }
    }
    if (longest >= 4) {
      found.push({ kind: "keyboard", start, length: longest, row: onRow });
      start += longest;
    } else {
      start++;
    }
  }
  return found;
}

export class PatternFinder {
  private readonly words: readonly string[];
  private readonly letterFor = new Map<string, string>();

  constructor(dictionary: readonly string[]) {
    this.words = [...dictionary].sort((a, b) => (a.length !== b.length ? b.length - a.length : a < b ? -1 : 1));
    for (const [mark, letter] of SUBSTITUTIONS) {
      this.letterFor.set(mark, letter);
    }
  }

  get dictionarySize(): number {
    return this.words.length;
  }

  // The lower-case text with every stand-in read as its letter; the length stays the same.
  plain(lower: string): string {
    return [...lower].map((ch) => this.letterFor.get(ch) ?? ch).join("");
  }

  private dictionaryWords(lower: string): Match[] {
    const plain = this.plain(lower);
    const found: Match[] = [];
    for (const word of this.words) {
      let at = plain.indexOf(word);
      while (at >= 0) {
        let substitutions = 0;
        for (let i = at; i < at + word.length; i++) {
          substitutions += plain[i] === lower[i] ? 0 : 1;
        }
        found.push({ kind: "word", start: at, length: word.length, word, substitutions });
        at = plain.indexOf(word, at + 1);
      }
    }
    return found;
  }

  // The patterns of a password that do not overlap, longest first, in reading order.
  // The password is given in lower case with its code points.
  cover(lower: string, codes: readonly number[]): Match[] {
    const candidates = [...this.dictionaryWords(lower), ...keyboardRuns(lower), ...sequences(codes), ...repeats(codes)];
    candidates.sort((a, b) => (a.length !== b.length ? b.length - a.length : a.start - b.start));
    const chosen: Match[] = [];
    for (const candidate of candidates) {
      const end = candidate.start + candidate.length;
      if (chosen.every((match) => end <= match.start || match.start + match.length <= candidate.start)) {
        chosen.push(candidate);
      }
    }
    return chosen.sort((a, b) => a.start - b.start);
  }

  // The bits an attacker who tries the pattern needs for the stretch it covers.
  bits(match: Match, profile: CharProfile): number {
    switch (match.kind) {
      case "sequence":
        return Math.log2(match.digits ? 10 : 26) + 1 + Math.log2(match.length);
      case "repeat":
        return profile.bitsPerCharacter + Math.log2(match.length);
      case "keyboard":
        return Math.log2(26) + 1 + Math.log2(match.length);
      case "word":
        return Math.log2(this.dictionarySize) + match.substitutions;
      default: {
        const unreachable: never = match;
        return unreachable;
      }
    }
  }
}
