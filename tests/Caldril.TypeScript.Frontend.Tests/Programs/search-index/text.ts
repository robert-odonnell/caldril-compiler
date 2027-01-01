const STOP_WORDS: readonly string[] = [
  "a", "all", "an", "and", "are", "as", "at", "before", "by", "can", "during", "each", "every", "for", "from", "in", "is", "its",
  "of", "on", "only", "over", "since", "the", "their", "them", "though", "through", "to", "was", "when", "with",
];

export interface Token {
  /** The index term: the lowercased word, stemmed. */
  readonly term: string;
  /** The ordinal of the word in its text; stop words are counted, so phrases keep their gaps. */
  readonly position: number;
  /** Where the word starts in the text, and where it ends (exclusive). */
  readonly start: number;
  readonly end: number;
}

function isWordChar(c: string): boolean {
  return (c >= "a" && c <= "z") || (c >= "A" && c <= "Z") || (c >= "0" && c <= "9");
}

function isVowel(c: string): boolean {
  return c === "a" || c === "e" || c === "i" || c === "o" || c === "u";
}

/** shipp -> ship, stopp -> stop; l, s and z stay doubled (fall, pass, buzz). */
function undouble(word: string): string {
  const last = word.at(-1);
  if (last === undefined || word.length < 3 || word.at(-2) !== last || isVowel(last) || "lsz".includes(last)) {
    return word;
  }
  return word.slice(0, word.length - 1);
}

/** A small suffix stripper: plurals, -ing, -ed, -ly and a final e. Not a full Porter stemmer. */
export function stem(word: string): string {
  let stemmed = word;
  if (stemmed.endsWith("sses")) {
    stemmed = stemmed.slice(0, stemmed.length - 2);
  } else if (stemmed.endsWith("ies") && stemmed.length > 4) {
    stemmed = stemmed.slice(0, stemmed.length - 3) + "y";
  } else if (stemmed.endsWith("s") && !stemmed.endsWith("ss") && !stemmed.endsWith("us") && stemmed.length > 3) {
    stemmed = stemmed.slice(0, stemmed.length - 1);
  }
  for (const suffix of ["ing", "ed"]) {
    const rest = stemmed.slice(0, Math.max(0, stemmed.length - suffix.length));
    if (stemmed.endsWith(suffix) && rest.length >= 3 && Array.from(rest).some(isVowel)) {
      stemmed = undouble(rest);
      break;
    }
  }
  if (stemmed.endsWith("ly") && stemmed.length > 4) {
    stemmed = stemmed.slice(0, stemmed.length - 2);
  }
  if (stemmed.endsWith("e") && stemmed.length > 3) {
    stemmed = stemmed.slice(0, stemmed.length - 1);
  }
  return stemmed;
}

export function isStopWord(word: string): boolean {
  return word.length < 2 || STOP_WORDS.includes(word.toLowerCase());
}

/** Splits text into words, lowercases them (ASCII), drops stop words and stems the rest. */
export function analyze(text: string): Token[] {
  const tokens: Token[] = [];
  let position = 0;
  let i = 0;
  while (i < text.length) {
    if (!isWordChar(text[i])) {
      i++;
      continue;
    }
    const start = i;
    while (i < text.length && isWordChar(text[i])) {
      i++;
    }
    const word = text.slice(start, i).toLowerCase();
    if (!isStopWord(word)) {
      tokens.push({ term: stem(word), position, start, end: i });
    }
    position++;
  }
  return tokens;
}
