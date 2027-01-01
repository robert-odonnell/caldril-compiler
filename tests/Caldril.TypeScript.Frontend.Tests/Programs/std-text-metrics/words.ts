import { List } from "./list.ts";
import { isLetter, isUpper, runsOf } from "./chars.ts";
import type { Run } from "./chars.ts";

export interface Tokens {
  readonly words: List<string>;
  // Figures such as 12, 3.5 and 1,200. They are not words, but a sentence may consist of them.
  readonly numbers: List<string>;
  readonly sentences: number;
}

const ABBREVIATIONS: readonly string[] = ["Dr", "Mr", "Mrs", "Ms", "St", "vs", "etc"];

function single(run: Run, allowed: string): boolean {
  return run.kind === "punctuation" && run.text.length === 1 && allowed.includes(run.text);
}

// A run that may begin a sentence: a capital letter, a figure, or an opening quote or bracket.
function opensSentence(run: Run): boolean {
  const first = run.text.slice(0, 1);
  return (run.kind === "letters" && isUpper(first)) || run.kind === "digits" || "\"'(".includes(first);
}

// Words, figures and the number of sentences. A sentence ends at a full stop, question mark or
// exclamation mark that closes the text or is followed by white space and a sentence opening;
// the full stop of a known abbreviation does not end one.
export function tokenize(text: string): Tokens {
  const runs = runsOf(text);
  const count = runs.length();
  const words = new List<string>();
  const numbers = new List<string>();
  let sentences = 0;
  let pending = 0;
  let abbreviationEnd = -1;
  let at = 0;
  // Takes the run at `at` and every "joiner, same kind" pair after it: don't, well-known, 1,200.
  const joined = (joiners: string): string => {
    const kind = runs.get(at).kind;
    let token = runs.get(at).text;
    while (at + 2 < count && single(runs.get(at + 1), joiners) && runs.get(at + 2).kind === kind) {
      token += runs.get(at + 1).text + runs.get(at + 2).text;
      at += 2;
    }
    at++;
    return token;
  };
  while (at < count) {
    const run = runs.get(at);
    if (run.kind === "letters") {
      const word = joined("'-");
      words.add(word);
      pending++;
      abbreviationEnd = ABBREVIATIONS.includes(word) ? at : -1;
    } else if (run.kind === "digits") {
      numbers.add(joined(".,"));
      pending++;
    } else {
      const stop = run.kind === "punctuation" && [...run.text].some((ch) => ch === "." || ch === "!" || ch === "?");
      const closesText = at + 1 === count;
      const before = at + 2 < count && runs.get(at + 1).kind === "spaces" && opensSentence(runs.get(at + 2));
      const trailing = at + 2 === count && runs.get(at + 1).kind === "spaces";
      const abbreviated = run.text === "." && abbreviationEnd === at;
      if (stop && !abbreviated && pending > 0 && (closesText || before || trailing)) {
        sentences++;
        pending = 0;
      }
      at++;
    }
  }
  return { words, numbers, sentences: pending > 0 ? sentences + 1 : sentences };
}

const VOWELS = "aeiouy";

function isVowel(ch: string): boolean {
  return ch !== "" && VOWELS.includes(ch);
}

// An estimate of the syllables in one stretch of lower-case letters: the groups of vowels, less
// a silent e at the end (make, makes, walked) but not the e of -le after a consonant (table).
function syllablesOfPart(letters: readonly string[]): number {
  let groups = 0;
  let inGroup = false;
  for (const ch of letters) {
    const vowel = isVowel(ch);
    if (vowel && !inGroup) {
      groups++;
    }
    inGroup = vowel;
  }
  const fromEnd = (back: number): string => (letters.at(-back) ?? "");
  // The e `back` letters from the end is silent after a consonant, unless that is the l of "-ble".
  const silent = (back: number): boolean => {
    const before = fromEnd(back + 1);
    const earlier = fromEnd(back + 2);
    const syllabicL = before === "l" && earlier !== "" && !isVowel(earlier);
    return fromEnd(back) === "e" && before !== "" && !isVowel(before) && !syllabicL;
  };
  if (silent(1)) {
    groups--;
  } else if (fromEnd(1) === "s" && silent(2) && !"sxzcg".includes(fromEnd(3))) {
    groups--;
  } else if (fromEnd(1) === "d" && silent(2) && fromEnd(3) !== "t" && fromEnd(3) !== "d") {
    groups--;
  }
  return groups < 1 ? 1 : groups;
}

// A hyphenated word is the sum of its parts; apostrophes are ignored.
export function syllables(word: string): number {
  let total = 0;
  for (const part of word.toLowerCase().split("-")) {
    const letters = [...part].filter(isLetter);
    if (letters.length > 0) {
      total += syllablesOfPart(letters);
    }
  }
  return total;
}
