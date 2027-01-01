/** An associative operation with a neutral element. */
export interface Monoid<T> {
  readonly identity: T;
  combine(a: T, b: T): T;
}

/** A commutative monoid in which every element can be taken away again. */
export interface Group<T> extends Monoid<T> {
  invert(a: T): T;
}

/** combine(a, a) is a, so two overlapping ranges may be combined into their union. */
export interface Idempotent<T> extends Monoid<T> {
  readonly idempotent: true;
}

export class QueryRangeError extends Error {
  readonly from: number;
  readonly to: number;
  readonly length: number;

  constructor(from: number, to: number, length: number) {
    super(`range ${from}..${to} does not fit 0..${length}`);
    this.name = "QueryRangeError";
    this.from = from;
    this.to = to;
    this.length = length;
  }
}

/** Ranges are half open: from is included, to is not. */
export function checkRange(from: number, to: number, length: number): void {
  if (!Number.isInteger(from) || !Number.isInteger(to) || from < 0 || to > length || from > to) {
    throw new QueryRangeError(from, to, length);
  }
}

/** The plain scan every structure is checked against. */
export function foldRange<T>(monoid: Monoid<T>, items: ReadonlyArray<T>, from: number, to: number): T {
  checkRange(from, to, items.length);
  let total = monoid.identity;
  for (let i = from; i < to; i++) total = monoid.combine(total, items[i]);
  return total;
}

export function gcd(a: number, b: number): number {
  let x = Math.abs(a);
  let y = Math.abs(b);
  while (y !== 0) {
    const rest = x % y;
    x = y;
    y = rest;
  }
  return x;
}

export class SumMonoid implements Group<number> {
  readonly identity: number = 0;
  combine(a: number, b: number): number {
    return a + b;
  }
  invert(a: number): number {
    return 0 - a;
  }
}

export class XorMonoid implements Group<number> {
  readonly identity: number = 0;
  combine(a: number, b: number): number {
    return a ^ b;
  }
  invert(a: number): number {
    return a;
  }
}

export class MinMonoid implements Idempotent<number> {
  readonly identity: number = Infinity;
  readonly idempotent: true = true;
  combine(a: number, b: number): number {
    return Math.min(a, b);
  }
}

export class MaxMonoid implements Idempotent<number> {
  readonly identity: number = -Infinity;
  readonly idempotent: true = true;
  combine(a: number, b: number): number {
    return Math.max(a, b);
  }
}

export class GcdMonoid implements Idempotent<number> {
  readonly identity: number = 0;
  readonly idempotent: true = true;
  combine(a: number, b: number): number {
    return gcd(a, b);
  }
}

/** Not commutative: a structure that swaps its operands is caught by this one. */
export class ConcatMonoid implements Monoid<string> {
  readonly identity: string = "";
  combine(a: string, b: string): string {
    return a + b;
  }
}

/** A minimum together with how many times it occurs. */
export type MinCount = [number, number];

export class MinCountMonoid implements Monoid<MinCount> {
  readonly identity: MinCount = [Infinity, 0];
  combine(a: MinCount, b: MinCount): MinCount {
    if (a[0] !== b[0]) return a[0] < b[0] ? a : b;
    return [a[0], a[1] + b[1]];
  }
}

/** Two monoids side by side: one pass answers both questions. */
export class PairMonoid<A, B> implements Monoid<[A, B]> {
  readonly identity: [A, B];
  private readonly first: Monoid<A>;
  private readonly second: Monoid<B>;

  constructor(first: Monoid<A>, second: Monoid<B>) {
    this.first = first;
    this.second = second;
    this.identity = [first.identity, second.identity];
  }

  combine(a: [A, B], b: [A, B]): [A, B] {
    return [this.first.combine(a[0], b[0]), this.second.combine(a[1], b[1])];
  }
}

/** Counts the triples of samples that break associativity and the samples the identity changes. */
export function lawFailures<T>(monoid: Monoid<T>, samples: ReadonlyArray<T>, same: (a: T, b: T) => boolean): number {
  let failures = 0;
  for (const a of samples) {
    if (!same(monoid.combine(monoid.identity, a), a) || !same(monoid.combine(a, monoid.identity), a)) failures++;
    for (const b of samples) {
      for (const c of samples) {
        const leftFirst = monoid.combine(monoid.combine(a, b), c);
        const rightFirst = monoid.combine(a, monoid.combine(b, c));
        if (!same(leftFirst, rightFirst)) failures++;
      }
    }
  }
  return failures;
}
