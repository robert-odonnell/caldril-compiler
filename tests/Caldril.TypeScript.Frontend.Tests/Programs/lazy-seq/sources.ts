import { Seq, SeqError } from "./seq.ts";
import type { Step } from "./seq.ts";

/** Counts the elements that have actually been produced, to show how little a pipeline pulls. */
export class Meter {
  pulled = 0;

  /** Answers the count so far and starts again from zero. */
  take(): number {
    const count = this.pulled;
    this.pulled = 0;
    return count;
  }
}

export function metered<T>(source: Seq<T>, meter: Meter): Seq<T> {
  return source.tap(() => {
    meter.pulled++;
  });
}

/** seed, next(seed), next(next(seed)), ... without end. */
export function iterate<T>(seed: T, next: (value: T) => T): Seq<T> {
  return new Seq<T>(() => {
    let value = seed;
    let started = false;
    return (): Step<T> => {
      if (started) value = next(value);
      started = true;
      return { done: false, value };
    };
  });
}

export function naturals(from = 0): Seq<number> {
  return iterate(from, (n) => n + 1);
}

export function range(from: number, to: number, step = 1): Seq<number> {
  if (step <= 0) throw new SeqError("range", `the step must be positive, got ${step}`);
  return iterate(from, (n) => n + step).takeWhile((n) => n < to);
}

/** The items over and over again. */
export function cycle<T>(items: ReadonlyArray<T>): Seq<T> {
  if (items.length === 0) throw new SeqError("cycle", "there is nothing to repeat");
  return naturals().map((n) => items[n % items.length]);
}

/** Grows a sequence from a state: `next` answers an element and the following state, or undefined to end. */
export function unfold<S, T>(seed: S, next: (state: S) => [T, S] | undefined): Seq<T> {
  return new Seq<T>(() => {
    let state = seed;
    let open = true;
    return (): Step<T> => {
      const produced = open ? next(state) : undefined;
      if (produced === undefined) {
        open = false;
        return { done: true };
      }
      state = produced[1];
      return { done: false, value: produced[0] };
    };
  });
}
