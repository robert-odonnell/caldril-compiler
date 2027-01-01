export interface Success<T> {
  readonly ok: true;
  readonly value: T;
  readonly next: number;
}

export interface Failure {
  readonly ok: false;
}

export type Step<T> = Success<T> | Failure;

const FAILED: Failure = { ok: false };

function listing(items: readonly string[]): string {
  if (items.length <= 1) {
    return items.join("");
  }
  return items.slice(0, items.length - 1).join(", ") + " or " + items[items.length - 1];
}

/** The line and column, both from 1, of an offset into a text. */
export function position(text: string, offset: number): [number, number] {
  let line = 1;
  let column = 1;
  for (let i = 0; i < offset && i < text.length; i++) {
    if (text[i] === "\n") {
      line++;
      column = 1;
    } else {
      column++;
    }
  }
  return [line, column];
}

export class ParseError extends Error {
  readonly offset: number;
  readonly line: number;
  readonly column: number;
  readonly expected: readonly string[];

  constructor(offset: number, line: number, column: number, expected: readonly string[], found: string) {
    super(`expected ${listing(expected)} but found ${found}`);
    this.name = "ParseError";
    this.offset = offset;
    this.line = line;
    this.column = column;
    this.expected = expected;
  }
}

/** The text being parsed, and the furthest point any parser failed at with what it wanted there. */
export class Source {
  readonly text: string;
  private furthest = 0;
  private expected: string[] = [];

  constructor(text: string) {
    this.text = text;
  }

  get furthestFailure(): number {
    return this.furthest;
  }

  fail(at: number, what: string): Failure {
    if (at > this.furthest) {
      this.furthest = at;
      this.expected = [what];
    } else if (at === this.furthest && !this.expected.includes(what)) {
      this.expected.push(what);
    }
    return FAILED;
  }

  mark(): [number, string[]] {
    return [this.furthest, [...this.expected]];
  }

  restore(furthest: number, expected: string[]): void {
    this.furthest = furthest;
    this.expected = expected;
  }

  error(): ParseError {
    const [line, column] = position(this.text, this.furthest);
    let found = "end of input";
    if (this.furthest < this.text.length) {
      const ch = this.text[this.furthest];
      found = ch === "\n" ? "end of line" : `'${ch}'`;
    }
    return new ParseError(this.furthest, line, column, [...this.expected].sort(), found);
  }
}

export class Parser<T> {
  readonly run: (source: Source, at: number) => Step<T>;

  constructor(run: (source: Source, at: number) => Step<T>) {
    this.run = run;
  }

  /** Parses the whole text or throws a ParseError for the furthest failure. */
  parse(text: string): T {
    const source = new Source(text);
    const step = this.run(source, 0);
    if (step.ok) {
      if (step.next === text.length) {
        return step.value;
      }
      source.fail(step.next, "end of input");
    }
    throw source.error();
  }

  map<U>(transform: (value: T) => U): Parser<U> {
    return new Parser<U>((source, at) => {
      const step = this.run(source, at);
      return step.ok ? { ok: true, value: transform(step.value), next: step.next } : step;
    });
  }

  /** This parser and then the next one, giving both results as a pair. */
  andThen<U>(following: Parser<U>): Parser<[T, U]> {
    return new Parser<[T, U]>((source, at) => {
      const first = this.run(source, at);
      if (!first.ok) {
        return first;
      }
      const second = following.run(source, first.next);
      if (!second.ok) {
        return second;
      }
      return { ok: true, value: [first.value, second.value], next: second.next };
    });
  }

  /** This parser and then the next one, whose result is dropped. */
  skip<U>(following: Parser<U>): Parser<T> {
    return this.andThen(following).map((pair) => pair[0]);
  }

  /** This parser, or the other one from the same place when this one fails. */
  or(other: Parser<T>): Parser<T> {
    return new Parser<T>((source, at) => {
      const step = this.run(source, at);
      return step.ok ? step : other.run(source, at);
    });
  }

  many(): Parser<T[]> {
    return new Parser<T[]>((source, at) => {
      const values: T[] = [];
      let next = at;
      for (;;) {
        const step = this.run(source, next);
        if (!step.ok || step.next === next) {
          return { ok: true, value: values, next };
        }
        values.push(step.value);
        next = step.next;
      }
    });
  }

  /** Zero or more of this parser with a separator between each two. */
  sepBy<S>(separator: Parser<S>): Parser<T[]> {
    const rest = separator.andThen(this).map((pair) => pair[1]).many();
    return this.andThen(rest).map(([first, others]) => [first, ...others]).or(succeed<T[]>([]));
  }

  optional(): Parser<T | undefined> {
    return new Parser<T | undefined>((source, at) => {
      const step = this.run(source, at);
      return step.ok ? step : { ok: true, value: undefined, next: at };
    });
  }

  /** Names this parser: when it fails without getting anywhere, the name is what was expected. */
  label(name: string): Parser<T> {
    return new Parser<T>((source, at) => {
      const [furthest, expected] = source.mark();
      const step = this.run(source, at);
      if (!step.ok && source.furthestFailure <= at) {
        source.restore(furthest, expected);
        return source.fail(at, name);
      }
      return step;
    });
  }
}

export function succeed<T>(value: T): Parser<T> {
  return new Parser<T>((_source, at) => ({ ok: true, value, next: at }));
}

export function literal(text: string): Parser<string> {
  return new Parser<string>((source, at) => {
    if (source.text.startsWith(text, at)) {
      return { ok: true, value: text, next: at + text.length };
    }
    return source.fail(at, `'${text}'`);
  });
}

/** One character that passes the test. */
export function satisfy(what: string, test: (ch: string) => boolean): Parser<string> {
  return new Parser<string>((source, at) => {
    if (at < source.text.length && test(source.text[at])) {
      return { ok: true, value: source.text[at], next: at + 1 };
    }
    return source.fail(at, what);
  });
}

/** The longest run of characters that pass the test: at least `least` of them. */
export function span(what: string, least: number, test: (ch: string) => boolean): Parser<string> {
  return new Parser<string>((source, at) => {
    let end = at;
    while (end < source.text.length && test(source.text[end])) {
      end++;
    }
    if (end - at < least) {
      return source.fail(end, what);
    }
    return { ok: true, value: source.text.slice(at, end), next: end };
  });
}

/** Succeeds, consuming nothing, exactly when the parser does not match here. */
export function not<T>(parser: Parser<T>, what: string): Parser<boolean> {
  return new Parser<boolean>((source, at) => {
    const [furthest, expected] = source.mark();
    const step = parser.run(source, at);
    source.restore(furthest, expected);
    return step.ok ? source.fail(at, what) : { ok: true, value: true, next: at };
  });
}

export function choice<T>(options: readonly Parser<T>[]): Parser<T> {
  return new Parser<T>((source, at) => {
    for (const option of options) {
      const step = option.run(source, at);
      if (step.ok) {
        return step;
      }
    }
    return FAILED;
  });
}

/** A parser built on first use, so that a grammar can refer to itself. */
export function lazy<T>(build: () => Parser<T>): Parser<T> {
  let built: Parser<T> | undefined;
  return new Parser<T>((source, at) => {
    built ??= build();
    return built.run(source, at);
  });
}

export function between<L, T, R>(open: Parser<L>, inner: Parser<T>, close: Parser<R>): Parser<T> {
  return open.andThen(inner).skip(close).map((pair) => pair[1]);
}

export function seq3<A, B, C>(a: Parser<A>, b: Parser<B>, c: Parser<C>): Parser<[A, B, C]> {
  return a.andThen(b).andThen(c).map(([[first, second], third]): [A, B, C] => [first, second, third]);
}

/** Reports where the parser started together with its result. */
export function located<T>(parser: Parser<T>): Parser<[number, T]> {
  return new Parser<[number, T]>((source, at) => {
    const step = parser.run(source, at);
    return step.ok ? { ok: true, value: [at, step.value], next: step.next } : step;
  });
}
