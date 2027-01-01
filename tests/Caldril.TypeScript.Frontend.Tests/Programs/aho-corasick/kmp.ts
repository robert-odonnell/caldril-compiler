import type { Match } from "./automaton.ts";

export interface Search {
  readonly positions: number[];
  // Symbol comparisons made, the cost that the prefix table saves.
  readonly comparisons: number;
}

// table[i] is the length of the longest proper prefix of pattern[0..i] that is also its suffix.
export function prefixTable(pattern: string): number[] {
  const table: number[] = [];
  let matched = 0;
  for (let i = 0; i < pattern.length; i++) {
    if (i === 0) {
      table.push(0);
      continue;
    }
    while (matched > 0 && pattern[i] !== pattern[matched]) {
      matched = table[matched - 1];
    }
    if (pattern[i] === pattern[matched]) {
      matched += 1;
    }
    table.push(matched);
  }
  return table;
}

export function kmpSearch(text: string, pattern: string): Search {
  const positions: number[] = [];
  if (pattern.length === 0) {
    return { positions, comparisons: 0 };
  }
  const table = prefixTable(pattern);
  let comparisons = 0;
  let matched = 0;
  for (let i = 0; i < text.length; i++) {
    for (;;) {
      comparisons += 1;
      if (text[i] === pattern[matched]) {
        matched += 1;
        break;
      }
      if (matched === 0) {
        break;
      }
      matched = table[matched - 1];
    }
    if (matched === pattern.length) {
      positions.push(i + 1 - pattern.length);
      matched = table[matched - 1];
    }
  }
  return { positions, comparisons };
}

export function naiveSearch(text: string, pattern: string): Search {
  const positions: number[] = [];
  let comparisons = 0;
  if (pattern.length === 0) {
    return { positions, comparisons };
  }
  for (let start = 0; start + pattern.length <= text.length; start++) {
    let length = 0;
    while (length < pattern.length) {
      comparisons += 1;
      if (text[start + length] !== pattern[length]) {
        break;
      }
      length += 1;
    }
    if (length === pattern.length) {
      positions.push(start);
    }
  }
  return { positions, comparisons };
}

// Every occurrence of every pattern, found the slow way, as a reference for the automaton.
export function naiveMatches(text: string, patterns: ReadonlyArray<string>): Match[] {
  const matches: Match[] = [];
  patterns.forEach((pattern, index) => {
    for (const start of naiveSearch(text, pattern).positions) {
      matches.push({ pattern: index, start, end: start + pattern.length });
    }
  });
  return matches;
}

export function sameNumbers(left: ReadonlyArray<number>, right: ReadonlyArray<number>): boolean {
  return left.length === right.length && left.every((value, i) => value === right[i]);
}
