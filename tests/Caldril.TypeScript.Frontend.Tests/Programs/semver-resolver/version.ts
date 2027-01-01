export class SemverError extends Error {
  readonly input: string;
  readonly position: number;

  constructor(input: string, position: number, detail: string) {
    super(`${detail} at ${position}`);
    this.name = "SemverError";
    this.input = input;
    this.position = position;
  }
}

/** A pre-release identifier: numeric ones compare as numbers and sort before the others. */
export type Identifier = string | number;

function isDigit(c: string): boolean {
  return c >= "0" && c <= "9";
}

function isIdentifierChar(c: string): boolean {
  return isDigit(c) || (c >= "a" && c <= "z") || (c >= "A" && c <= "Z") || c === "-";
}

function allDigits(word: string): boolean {
  return Array.from(word).every(isDigit);
}

/** A cursor over the text of a version or a range; positions are 0-based. */
export class Scanner {
  readonly text: string;
  position = 0;

  constructor(text: string) {
    this.text = text;
  }

  get done(): boolean {
    return this.position >= this.text.length;
  }

  /** The next character, or an empty string at the end. */
  peek(): string {
    return this.position < this.text.length ? this.text[this.position] : "";
  }

  eat(token: string): boolean {
    if (!this.text.startsWith(token, this.position)) {
      return false;
    }
    this.position += token.length;
    return true;
  }

  skipSpaces(): void {
    while (this.peek() === " ") {
      this.position++;
    }
  }

  error(detail: string, at: number = this.position): SemverError {
    return new SemverError(this.text, at, detail);
  }

  private run(accept: (c: string) => boolean): string {
    const start = this.position;
    while (this.position < this.text.length && accept(this.text[this.position])) {
      this.position++;
    }
    return this.text.slice(start, this.position);
  }

  /** A run of digits with no leading zero. */
  number(what: string): number {
    const start = this.position;
    const digits = this.run(isDigit);
    if (digits === "") {
      throw this.error(`expected the ${what} number`, start);
    }
    if (digits.length > 1 && digits.startsWith("0")) {
      throw this.error(`the ${what} number has a leading zero`, start);
    }
    return parseInt(digits, 10);
  }

  /** Dot-separated identifiers; a numeric one may not have a leading zero when `strict`. */
  words(what: string, strict: boolean): string[] {
    const words: string[] = [];
    do {
      const start = this.position;
      const word = this.run(isIdentifierChar);
      if (word === "") {
        throw this.error(`empty ${what} identifier`, start);
      }
      if (strict && word.length > 1 && word.startsWith("0") && allDigits(word)) {
        throw this.error(`numeric ${what} identifier has a leading zero`, start);
      }
      words.push(word);
    } while (this.eat("."));
    return words;
  }
}

function compareIdentifiers(a: Identifier, b: Identifier): number {
  if (typeof a === "number") {
    return typeof b === "number" ? Math.sign(a - b) : -1;
  }
  if (typeof b === "number") {
    return 1;
  }
  return a < b ? -1 : a > b ? 1 : 0;
}

export class Version {
  readonly major: number;
  readonly minor: number;
  readonly patch: number;
  readonly prerelease: readonly Identifier[];
  readonly build: readonly string[];

  private constructor(major: number, minor: number, patch: number, prerelease: readonly Identifier[], build: readonly string[]) {
    this.major = major;
    this.minor = minor;
    this.patch = patch;
    this.prerelease = prerelease;
    this.build = build;
  }

  static of(major: number, minor: number, patch: number, prerelease: readonly Identifier[] = []): Version {
    return new Version(major, minor, patch, prerelease, []);
  }

  static parse(text: string): Version {
    const scanner = new Scanner(text);
    const core: number[] = [];
    for (const what of ["major", "minor", "patch"]) {
      if (core.length > 0 && !scanner.eat(".")) {
        throw scanner.error(scanner.done ? "expected '.' before the end" : `expected '.', found '${scanner.peek()}'`);
      }
      core.push(scanner.number(what));
    }
    const [prerelease, build] = Version.readTags(scanner);
    if (!scanner.done) {
      throw scanner.error(`unexpected '${scanner.peek()}'`);
    }
    return new Version(core[0], core[1], core[2], prerelease, build);
  }

  /** The optional `-pre.release` and `+build` parts that may follow major.minor.patch. */
  static readTags(scanner: Scanner): [Identifier[], string[]] {
    const prerelease: Identifier[] = scanner.eat("-")
      ? scanner.words("pre-release", true).map((word) => (allDigits(word) ? parseInt(word, 10) : word))
      : [];
    const build = scanner.eat("+") ? scanner.words("build", false) : [];
    return [prerelease, build];
  }

  /** Precedence as the SemVer specification orders it; build metadata takes no part. */
  static compare(a: Version, b: Version): number {
    const core = [a.major - b.major, a.minor - b.minor, a.patch - b.patch].find((difference) => difference !== 0);
    if (core !== undefined) {
      return Math.sign(core);
    }
    if (a.prerelease.length === 0 || b.prerelease.length === 0) {
      // A release outranks any of its pre-releases.
      return a.prerelease.length === b.prerelease.length ? 0 : a.prerelease.length === 0 ? 1 : -1;
    }
    const shared = Math.min(a.prerelease.length, b.prerelease.length);
    for (let i = 0; i < shared; i++) {
      const order = compareIdentifiers(a.prerelease[i], b.prerelease[i]);
      if (order !== 0) {
        return order;
      }
    }
    return Math.sign(a.prerelease.length - b.prerelease.length);
  }

  get isPrerelease(): boolean {
    return this.prerelease.length > 0;
  }

  sameTriple(other: Version): boolean {
    return this.major === other.major && this.minor === other.minor && this.patch === other.patch;
  }

  toString(): string {
    const pre = this.isPrerelease ? `-${this.prerelease.join(".")}` : "";
    const build = this.build.length > 0 ? `+${this.build.join(".")}` : "";
    return `${this.major}.${this.minor}.${this.patch}${pre}${build}`;
  }
}
