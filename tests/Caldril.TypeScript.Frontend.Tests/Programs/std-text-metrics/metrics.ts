import { List } from "./list.ts";
import { isLetter } from "./chars.ts";
import { syllables, tokenize } from "./words.ts";

export class MetricsError extends Error {
  readonly title: string;

  constructor(title: string, message: string) {
    super(`${title}: ${message}`);
    this.name = "MetricsError";
    this.title = title;
  }
}

export type Band = "very easy" | "easy" | "fairly easy" | "plain" | "fairly hard" | "hard" | "very hard";

// The counts readability formulas are built from, for one text.
export class TextMetrics {
  readonly title: string;
  readonly words: List<string>;
  readonly numbers: List<string>;
  readonly sentences: number;
  // The syllable estimate of each word, in the order of `words`.
  readonly syllableEstimates = new List<number>();
  // lengths.get(n) is the number of words with n letters.
  readonly lengths = new List<number>();

  constructor(title: string, text: string) {
    this.title = title;
    const tokens = tokenize(text);
    this.words = tokens.words;
    this.numbers = tokens.numbers;
    this.sentences = tokens.sentences;
    for (let i = 0; i < this.words.length(); i++) {
      const word = this.words.get(i);
      this.syllableEstimates.add(syllables(word));
      const letters = [...word].filter(isLetter).length;
      while (this.lengths.length() <= letters) {
        this.lengths.add(0);
      }
      this.lengths.set(letters, this.lengths.get(letters) + 1);
    }
  }

  get wordCount(): number {
    return this.words.length();
  }

  get syllableCount(): number {
    let total = 0;
    for (let i = 0; i < this.syllableEstimates.length(); i++) {
      total += this.syllableEstimates.get(i);
    }
    return total;
  }

  // Words of three syllables or more.
  get polysyllables(): number {
    let count = 0;
    for (let i = 0; i < this.syllableEstimates.length(); i++) {
      count += this.syllableEstimates.get(i) >= 3 ? 1 : 0;
    }
    return count;
  }

  private requireWords(): void {
    if (this.wordCount === 0 || this.sentences === 0) {
      throw new MetricsError(this.title, "a text without words has no readability score");
    }
  }

  get wordsPerSentence(): number {
    this.requireWords();
    return this.wordCount / this.sentences;
  }

  get syllablesPerWord(): number {
    this.requireWords();
    return this.syllableCount / this.wordCount;
  }

  // The mean number of letters in a word, and the standard deviation around it.
  letterSpread(): [number, number] {
    this.requireWords();
    let sum = 0;
    let squares = 0;
    for (let n = 0; n < this.lengths.length(); n++) {
      sum += n * this.lengths.get(n);
      squares += n * n * this.lengths.get(n);
    }
    const mean = sum / this.wordCount;
    return [mean, Math.sqrt(squares / this.wordCount - mean * mean)];
  }

  // Flesch reading ease: higher is easier, and plain English scores about 60 to 70.
  readingEase(): number {
    return 206.835 - 1.015 * this.wordsPerSentence - 84.6 * this.syllablesPerWord;
  }

  // Flesch-Kincaid: the school year a reader needs.
  gradeLevel(): number {
    return 0.39 * this.wordsPerSentence + 11.8 * this.syllablesPerWord - 15.59;
  }

  // McLaughlin's SMOG grade, from the polysyllables in thirty sentences.
  smog(): number {
    this.requireWords();
    return 1.043 * Math.sqrt((this.polysyllables * 30) / this.sentences) + 3.1291;
  }

  band(): Band {
    const ease = this.readingEase();
    const bands: Band[] = ["very easy", "easy", "fairly easy", "plain", "fairly hard", "hard"];
    const floors = [90, 80, 70, 60, 50, 30];
    const index = floors.findIndex((floor) => ease >= floor);
    return index < 0 ? "very hard" : bands.at(index) ?? "very hard";
  }

  // The first of the words with the most letters, or undefined for a text without words.
  longestWord(): string | undefined {
    const most = this.lengths.length() - 1;
    for (let i = 0; i < this.words.length(); i++) {
      if ([...this.words.get(i)].filter(isLetter).length === most) {
        return this.words.get(i);
      }
    }
    return undefined;
  }
}

// How often each ASCII letter occurs, capitals counted with small letters; most frequent first.
export function letterCounts(text: string): [string, number][] {
  const counts = new Map<string, number>();
  for (const ch of text) {
    if (isLetter(ch)) {
      const letter = ch.toLowerCase();
      counts.set(letter, (counts.get(letter) ?? 0) + 1);
    }
  }
  return [...counts].sort((a, b) => (a[1] !== b[1] ? b[1] - a[1] : a[0] < b[0] ? -1 : 1));
}

// Shannon entropy of the letter distribution, in bits per letter.
export function letterEntropy(text: string): number {
  const counts = letterCounts(text);
  const total = counts.reduce((sum, entry) => sum + entry[1], 0);
  let bits = 0;
  for (const entry of counts) {
    const share = entry[1] / total;
    bits -= share * Math.log2(share);
  }
  return bits;
}
