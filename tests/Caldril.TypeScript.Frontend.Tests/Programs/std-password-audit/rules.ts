import type { CharProfile } from "./chars.ts";
import type { Match } from "./patterns.ts";

// Everything the rules look at, worked out once for each password.
export interface Subject {
  readonly identifier: string;
  readonly password: string;
  // The password in lower case, and with digits and marks read as the letters they stand for.
  readonly lower: string;
  readonly plain: string;
  readonly profile: CharProfile;
  readonly matches: readonly Match[];
  // The entropy estimate from the alphabet alone, and with the patterns taken into account.
  readonly rawBits: number;
  readonly effectiveBits: number;
}

export interface Contribution {
  readonly rule: string;
  readonly score: number;
  readonly finding?: string;
}

// A rule of the policy adds to the score or takes from it, and may say why.
export interface PolicyRule {
  readonly name: string;
  assess(subject: Subject): Contribution | undefined;
}

export class LengthRule implements PolicyRule {
  readonly name = "length";
  private readonly minimum: number;

  constructor(minimum: number) {
    this.minimum = minimum;
  }

  assess(subject: Subject): Contribution {
    const length = subject.profile.length;
    if (length < this.minimum) {
      return { rule: this.name, score: -15, finding: `${length} characters, the minimum is ${this.minimum}` };
    }
    // Ten points at the minimum and ten more for every four characters, up to thirty.
    return { rule: this.name, score: Math.min(30, 10 + 10 * Math.floor((length - this.minimum) / 4)) };
  }
}

export class VarietyRule implements PolicyRule {
  readonly name = "variety";

  assess(subject: Subject): Contribution | undefined {
    const classes = subject.profile.classes;
    if (classes.length === 0) {
      return undefined;
    }
    if (subject.profile.hexOnly) {
      return { rule: this.name, score: 8, finding: "hex digits only: 4 bits a character" };
    }
    if (classes.length === 1) {
      return { rule: this.name, score: 0, finding: `only ${classes[0]}` };
    }
    return { rule: this.name, score: 8 * (classes.length - 1) };
  }
}

export class EntropyRule implements PolicyRule {
  readonly name = "entropy";

  assess(subject: Subject): Contribution {
    const score = Math.min(40, Math.floor(subject.effectiveBits / 2));
    if (subject.profile.length > 0 && subject.profile.distinct * 2 <= subject.profile.length) {
      const finding = `few different characters: ${subject.profile.distinct} in ${subject.profile.length}`;
      return { rule: this.name, score, finding };
    }
    return { rule: this.name, score };
  }
}

// A rule about one kind of pattern: a penalty for every match of the kind, up to a cap.
abstract class PatternRule implements PolicyRule {
  abstract readonly name: string;
  protected abstract readonly penalty: number;
  protected abstract readonly cap: number;

  // What to say about a match, if it is of this rule's kind.
  protected abstract describe(match: Match, subject: Subject): string | undefined;

  assess(subject: Subject): Contribution | undefined {
    const notes: string[] = [];
    for (const match of subject.matches) {
      const note = this.describe(match, subject);
      if (note !== undefined) {
        notes.push(note);
      }
    }
    if (notes.length === 0) {
      return undefined;
    }
    return { rule: this.name, score: -Math.min(this.cap, this.penalty * notes.length), finding: notes.join(", ") };
  }
}

function stretch(subject: Subject, match: Match): string {
  return subject.password.slice(match.start, match.start + match.length);
}

export class SequenceRule extends PatternRule {
  override readonly name = "sequence";
  protected override readonly penalty = 10;
  protected override readonly cap = 20;

  protected override describe(match: Match, subject: Subject): string | undefined {
    return match.kind === "sequence" ? `${match.direction} run '${stretch(subject, match)}'` : undefined;
  }
}

export class RepeatRule extends PatternRule {
  override readonly name = "repeat";
  protected override readonly penalty = 10;
  protected override readonly cap = 20;

  protected override describe(match: Match, subject: Subject): string | undefined {
    return match.kind === "repeat" ? `'${subject.password.slice(match.start, match.start + 1)}' ${match.length} times` : undefined;
  }
}

export class KeyboardRule extends PatternRule {
  override readonly name = "keyboard";
  protected override readonly penalty = 15;
  protected override readonly cap = 30;

  protected override describe(match: Match, subject: Subject): string | undefined {
    return match.kind === "keyboard" ? `keys '${stretch(subject, match)}' of the row ${match.row}` : undefined;
  }
}

export class WordRule extends PatternRule {
  override readonly name = "word";
  protected override readonly penalty = 20;
  protected override readonly cap = 40;

  protected override describe(match: Match, subject: Subject): string | undefined {
    if (match.kind !== "word") {
      return undefined;
    }
    const written = stretch(subject, match);
    const disguise = match.substitutions === 0 ? "" : ` written '${written}'`;
    return `common word '${match.word}'${disguise}`;
  }
}

// The password must not contain the account's identifier, however it is dressed up.
export class IdentifierRule implements PolicyRule {
  readonly name = "account";

  assess(subject: Subject): Contribution | undefined {
    const name = subject.identifier.toLowerCase();
    if (name.length < 3) {
      return undefined;
    }
    const at = subject.lower.includes(name) ? subject.lower.indexOf(name) : subject.plain.indexOf(name);
    if (at < 0) {
      return undefined;
    }
    return { rule: this.name, score: -30, finding: `contains the identifier at position ${at}` };
  }
}

export function standardPolicy(minimumLength: number): PolicyRule[] {
  return [
    new LengthRule(minimumLength),
    new VarietyRule(),
    new EntropyRule(),
    new WordRule(),
    new KeyboardRule(),
    new SequenceRule(),
    new RepeatRule(),
    new IdentifierRule(),
  ];
}
