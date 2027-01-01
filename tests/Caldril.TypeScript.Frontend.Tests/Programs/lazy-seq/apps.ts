import { Seq } from "./seq.ts";
import type { Step } from "./seq.ts";
import { iterate, unfold } from "./sources.ts";

/** The primes in order, each tested against the primes found before it in the same traversal. */
export function primes(): Seq<number> {
  return new Seq<number>(() => {
    const found: number[] = [];
    let candidate = 1;
    return (): Step<number> => {
      for (;;) {
        candidate++;
        const tested = candidate;
        const divisor = Seq.from(found)
          .takeWhile((prime) => prime * prime <= tested)
          .find((prime) => tested % prime === 0);
        if (divisor === undefined) {
          found.push(tested);
          return { done: false, value: tested };
        }
      }
    };
  });
}

/** The Collatz trajectory of a number, up to but not including the final 1. */
export function collatz(start: number): Seq<number> {
  return iterate(start, (n) => (n % 2 === 0 ? n / 2 : 3 * n + 1)).takeWhile((n) => n !== 1);
}

export function fibonacci(): Seq<number> {
  return unfold<[number, number], number>([0, 1], ([a, b]) => [a, [b, a + b]]);
}

/** The digits of a whole number, lowest first. */
export function digits(value: number): Seq<number> {
  return unfold(value, (rest) => (rest === 0 ? undefined : [rest % 10, Math.floor(rest / 10)]));
}
