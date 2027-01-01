export interface Position {
  readonly line: number;
  readonly column: number;
}

type Success<T> = { readonly ok: true; readonly value: T; readonly index: number };
type Failed = { readonly ok: false; readonly index: number; readonly expected: readonly string[] };
export type Result<T> = Success<T> | Failed;

const success = <T>(value: T, index: number): Success<T> => ({ ok: true, value, index });
const failure = (index: number, ...expected: string[]): Failed => ({ ok: false, index, expected });

export class ParseError extends SyntaxError {
  constructor(readonly input: string, readonly index: number, expected: readonly string[]) {
    const { line, column } = positionOf(input, index);
    const found = index < input.length ? JSON.stringify(input[index]) : "the end";
    super(`${line}:${column}: expected ${[...new Set(expected)].join(" or ")}, found ${found}`);
  }
}

export function positionOf(input: string, index: number): Position {
  const lines = input.slice(0, index).split("\n");
  return { line: lines.length, column: lines[lines.length - 1].length + 1 };
}

export class Parser<T> {
  constructor(readonly run: (input: string, index: number) => Result<T>) {}

  parse(input: string): T {
    const result = this.skip(end).run(input, 0);
    if (!result.ok) throw new ParseError(input, result.index, result.expected);
    return result.value;
  }

  map<U>(f: (value: T) => U): Parser<U> {
    return this.chain((value) => succeed(f(value)));
  }

  chain<U>(f: (value: T) => Parser<U>): Parser<U> {
    return new Parser((input, index) => {
      const result = this.run(input, index);
      return result.ok ? f(result.value).run(input, result.index) : result;
    });
  }

  or<U>(other: Parser<U>): Parser<T | U> {
    return new Parser<T | U>((input, index): Result<T | U> => {
      const first = this.run(input, index);
      if (first.ok || first.index > index) return first;
      const second = other.run(input, index);
      return second.ok || second.index > index ? second : failure(index, ...first.expected, ...second.expected);
    });
  }

  then<U>(other: Parser<U>): Parser<U> {
    return this.chain(() => other);
  }

  skip<U>(other: Parser<U>): Parser<T> {
    return this.chain((value) => other.map(() => value));
  }

  optional(): Parser<T | undefined> {
    return this.or(succeed(undefined));
  }

  else<U>(fallback: U): Parser<T | U> {
    return this.or(succeed(fallback));
  }

  many(least = 0): Parser<T[]> {
    return new Parser((input, start) => {
      const values: T[] = [];
      let index = start;
      for (;;) {
        const result = this.run(input, index);
        if (!result.ok) {
          if (result.index > index || values.length < least) return result;
          return success(values, index);
        }
        if (result.index === index) throw new Error("many() of a parser that takes nothing");
        values.push(result.value);
        index = result.index;
      }
    });
  }

  separatedBy<U>(separator: Parser<U>): Parser<T[]> {
    const more = separator.then(this).many();
    return this.chain((first) => more.map((rest) => [first, ...rest])).else<T[]>([]);
  }

  named(name: string): Parser<T> {
    return new Parser((input, index) => {
      const result = this.run(input, index);
      return result.ok || result.index > index ? result : failure(index, name);
    });
  }

  trim(): Parser<T> {
    return this.skip(spaces);
  }
}

export const succeed = <T>(value: T) => new Parser<T>((_, index) => success(value, index));

export function literal<const S extends string>(text: S): Parser<S> {
  return new Parser((input, index) => (input.startsWith(text, index) ? success(text, index + text.length) : failure(index, `"${text}"`)));
}

export function regex(pattern: RegExp, name = String(pattern)): Parser<string> {
  const start = new RegExp(`^(?:${pattern.source})`, pattern.flags);
  return new Parser((input, index) => {
    const match = start.exec(input.slice(index));
    return match ? success(match[0], index + match[0].length) : failure(index, name);
  });
}

export const pair = <A, B>(a: Parser<A>, b: Parser<B>): Parser<[A, B]> => a.chain((first) => b.map((second): [A, B] => [first, second]));

export function triple<A, B, C>(a: Parser<A>, b: Parser<B>, c: Parser<C>): Parser<[A, B, C]> {
  return a.chain((first) => pair(b, c).map(([second, third]): [A, B, C] => [first, second, third]));
}

export const lazy = <T>(make: () => Parser<T>): Parser<T> => new Parser((input, index) => make().run(input, index));
export const oneOf = <T>(first: Parser<T>, ...others: Parser<T>[]): Parser<T> => others.reduce((all, next) => all.or(next), first);
export const spaces = regex(/\s*/, "space");
export const end = new Parser<string>((input, index) => (index === input.length ? success("", index) : failure(index, "the end")));

/** `a - b - c` as `(a - b) - c`. */
export function leftAssociative<T, O>(operand: Parser<T>, operator: Parser<O>, combine: (left: T, op: O, right: T) => T): Parser<T> {
  return pair(operand, pair(operator, operand).many()).map(([first, rest]) => rest.reduce((left, [op, right]) => combine(left, op, right), first));
}
