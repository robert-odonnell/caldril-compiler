import { AhoCorasick, StreamMatcher } from "./automaton.ts";
import type { Match } from "./automaton.ts";

export interface FilterOptions {
  // Mask a listed word only where it stands alone, not inside a longer word.
  readonly wholeWords?: boolean;
  readonly maskSymbol?: string;
}

export interface FilterReport {
  readonly text: string;
  readonly hits: ReadonlyMap<string, number>;
  readonly maskedSymbols: number;
}

function isLetter(text: string, index: number): boolean {
  const code = text.codePointAt(index);
  if (code === undefined) {
    return false;
  }
  return (code >= 97 && code <= 122) || (code >= 65 && code <= 90);
}

// Masks listed words in a text, ignoring ASCII case. Overlapping hits are masked as one run.
export class WordFilter {
  private readonly automaton: AhoCorasick;
  private readonly wholeWords: boolean;
  private readonly maskSymbol: string;

  constructor(words: ReadonlyArray<string>, options: FilterOptions = {}) {
    this.automaton = new AhoCorasick(words.map((word) => word.toLowerCase()));
    this.wholeWords = options.wholeWords ?? false;
    this.maskSymbol = options.maskSymbol ?? "*";
  }

  private accepts(text: string, match: Match): boolean {
    if (!this.wholeWords) {
      return true;
    }
    return !isLetter(text, match.start - 1) && !isLetter(text, match.end);
  }

  apply(text: string): FilterReport {
    const lowered = text.toLowerCase();
    const matches = this.automaton.search(lowered).filter((match) => this.accepts(lowered, match));
    const hits = new Map<string, number>();
    for (const match of matches) {
      const word = this.automaton.patterns[match.pattern];
      hits.set(word, (hits.get(word) ?? 0) + 1);
    }
    const runs = mergeRanges(matches.map((match): [number, number] => [match.start, match.end]));
    const pieces: string[] = [];
    let at = 0;
    let maskedSymbols = 0;
    for (const [start, end] of runs) {
      pieces.push(text.slice(at, start), this.maskSymbol.repeat(end - start));
      maskedSymbols += end - start;
      at = end;
    }
    pieces.push(text.slice(at));
    return { text: pieces.join(""), hits, maskedSymbols };
  }
}

// Sorts half-open ranges and joins those that overlap or touch.
export function mergeRanges(ranges: ReadonlyArray<[number, number]>): [number, number][] {
  const sorted = [...ranges].sort((a, b) => (a[0] !== b[0] ? a[0] - b[0] : a[1] - b[1]));
  const merged: [number, number][] = [];
  for (const [start, end] of sorted) {
    const last = merged.at(-1);
    if (last !== undefined && start <= last[1]) {
      last[1] = Math.max(last[1], end);
    } else {
      merged.push([start, end]);
    }
  }
  return merged;
}

export class SequenceError extends Error {
  readonly base: string;
  readonly position: number;

  constructor(base: string, position: number) {
    super(`"${base}" at position ${position} is not one of A, C, G, T`);
    this.name = "SequenceError";
    this.base = base;
    this.position = position;
  }
}

const BASES = "ACGT";
const COMPLEMENTS = "TGCA";

function complementOf(base: string, position: number): string {
  const index = BASES.indexOf(base);
  if (index < 0) {
    throw new SequenceError(base, position);
  }
  return COMPLEMENTS[index];
}

export function reverseComplement(bases: string): string {
  const out: string[] = [];
  for (let i = bases.length - 1; i >= 0; i--) {
    out.push(complementOf(bases[i], i));
  }
  return out.join("");
}

export interface Motif {
  readonly name: string;
  readonly bases: string;
}

export interface MotifCount {
  readonly motif: Motif;
  readonly forward: number;
  // Occurrences of the reverse complement: none for a motif that reads the same on both strands.
  readonly reverse: number;
  readonly palindrome: boolean;
}

// Counts motifs on both strands of a sequence that arrives in pieces, in one pass over the bases.
export class MotifCounter {
  private readonly motifs: ReadonlyArray<Motif>;
  private readonly matcher: StreamMatcher;
  // For each motif, its pattern in the automaton and the pattern of its reverse complement.
  private readonly strands: [number, number | undefined][] = [];
  private readonly counts: number[];

  constructor(motifs: ReadonlyArray<Motif>) {
    this.motifs = motifs;
    const patterns: string[] = [];
    for (const motif of motifs) {
      const mirrored = reverseComplement(motif.bases);
      patterns.push(motif.bases);
      if (mirrored === motif.bases) {
        this.strands.push([patterns.length - 1, undefined]);
      } else {
        patterns.push(mirrored);
        this.strands.push([patterns.length - 2, patterns.length - 1]);
      }
    }
    this.matcher = new StreamMatcher(new AhoCorasick(patterns));
    this.counts = patterns.map(() => 0);
  }

  feed(chunk: string): void {
    for (let i = 0; i < chunk.length; i++) {
      complementOf(chunk[i], this.matcher.consumed + i);
    }
    this.matcher.scan(chunk, (match) => {
      this.counts[match.pattern] += 1;
    });
  }

  get basesRead(): number {
    return this.matcher.consumed;
  }

  report(): MotifCount[] {
    return this.motifs.map((motif, index) => {
      const [forward, reverse] = this.strands[index];
      const mirrored = reverse === undefined ? 0 : this.counts[reverse];
      return { motif, forward: this.counts[forward], reverse: mirrored, palindrome: reverse === undefined };
    });
  }
}

// A reproducible pseudo-random sequence (the Park-Miller generator, taken modulo four).
export function randomSequence(length: number, seed: number): string {
  const bases: string[] = [];
  let state = seed;
  for (let i = 0; i < length; i++) {
    state = (state * 48271) % 2147483647;
    bases.push(BASES[Math.floor(state / 4096) % 4]);
  }
  return bases.join("");
}
