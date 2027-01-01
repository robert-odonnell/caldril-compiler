import { Ascii } from "./ascii.ts";
import { List } from "./list.ts";
import { asciiCodes, CharProfile } from "./chars.ts";
import type { PatternFinder } from "./patterns.ts";
import type { Contribution, PolicyRule, Subject } from "./rules.ts";

const ascii = Ascii;

export type Rating = "weak" | "fair" | "good" | "strong";

export const RATINGS: readonly Rating[] = ["weak", "fair", "good", "strong"];

export function rate(score: number): Rating {
  if (score < 25) {
    return "weak";
  }
  if (score < 50) {
    return "fair";
  }
  return score < 75 ? "good" : "strong";
}

export function joined(items: List<string>, separator: string): string {
  let text = "";
  for (let i = 0; i < items.length(); i++) {
    text += i === 0 ? items.get(i) : `${separator}${items.get(i)}`;
  }
  return text;
}

export class Report {
  readonly subject: Subject;
  readonly contributions: readonly Contribution[];
  readonly findings = new List<string>();

  constructor(subject: Subject, contributions: readonly Contribution[]) {
    this.subject = subject;
    this.contributions = contributions;
    for (const contribution of contributions) {
      if (contribution.finding !== undefined) {
        this.findings.add(contribution.finding);
      }
    }
  }

  get score(): number {
    return this.contributions.reduce((sum, contribution) => sum + contribution.score, 0);
  }

  get rating(): Rating {
    return rate(this.score);
  }

  // "length +10 variety +16 word -20"
  get breakdown(): string {
    return this.contributions
      .map((contribution) => `${contribution.rule} ${contribution.score < 0 ? "" : "+"}${contribution.score}`)
      .join(" ");
  }
}

export class Auditor {
  private readonly finder: PatternFinder;
  private readonly rules: readonly PolicyRule[];

  constructor(finder: PatternFinder, rules: readonly PolicyRule[]) {
    this.finder = finder;
    this.rules = rules;
  }

  // Throws an InputError for a password or identifier that is not printable ASCII.
  audit(identifier: string, password: string): Report {
    asciiCodes(identifier);
    const profile = new CharProfile(asciiCodes(password));
    const lower = password.toLowerCase();
    const matches = this.finder.cover(lower, asciiCodes(lower));
    const covered = matches.reduce((sum, match) => sum + match.length, 0);
    const patternBits = matches.reduce((sum, match) => sum + this.finder.bits(match, profile), 0);
    const subject: Subject = {
      identifier,
      password,
      lower,
      plain: this.finder.plain(lower),
      profile,
      matches,
      rawBits: profile.length * profile.bitsPerCharacter,
      effectiveBits: (profile.length - covered) * profile.bitsPerCharacter + patternBits,
    };
    const contributions: Contribution[] = [];
    for (const rule of this.rules) {
      const contribution = rule.assess(subject);
      if (contribution !== undefined) {
        contributions.push(contribution);
      }
    }
    return new Report(subject, contributions);
  }
}

const RESERVED = ["admin", "root", "system", "guest"];

// What is wrong with an account identifier: three to sixteen characters, a letter first,
// then lower-case letters, digits and single dots, dashes or underscores between them.
export function identifierProblems(identifier: string): List<string> {
  const codes = asciiCodes(identifier);
  const problems = new List<string>();
  if (codes.length < 3 || codes.length > 16) {
    problems.add(`${codes.length} characters, 3 to 16 are allowed`);
  }
  if (codes.length > 0 && !ascii.isAsciiAlpha(codes[0])) {
    problems.add("does not start with a letter");
  }
  let previousMark = false;
  codes.forEach((code, position) => {
    const ch = String.fromCodePoint(code);
    const mark = ch === "." || ch === "-" || ch === "_";
    if (ascii.isAsciiUpper(code)) {
      problems.add(`upper-case '${ch}' at ${position}`);
    } else if (ascii.isAsciiWhitespace(code)) {
      problems.add(`a space at ${position}`);
    } else if (!mark && !ascii.isAsciiAlnum(code)) {
      problems.add(`'${ch}' at ${position} is not allowed`);
    } else if (mark && (previousMark || position === codes.length - 1)) {
      problems.add(`'${ch}' at ${position} must stand between letters or digits`);
    }
    previousMark = mark;
  });
  if (RESERVED.includes(identifier.toLowerCase())) {
    problems.add("a reserved name");
  }
  return problems;
}
