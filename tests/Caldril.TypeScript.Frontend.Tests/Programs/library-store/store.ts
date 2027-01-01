export type Listener<T> = (value: T, previous: T) => void;
export type Unsubscribe = () => void;
export type Equality<T> = (a: T, b: T) => boolean;
export type Update<S> = (state: S) => S;

export interface Readable<T> {
  get(): T;
  subscribe(listener: Listener<T>): Unsubscribe;
}

/** Whether two lists hold the same items. */
export const sameItems = <T>(a: readonly T[], b: readonly T[]): boolean =>
  a === b || (a.length === b.length && a.every((item, index) => Object.is(item, b[index])));

export class Store<S extends object> implements Readable<S> {
  #state: S;
  #listeners = new Set<Listener<S>>();
  #batch = 0;
  #before: S | null = null;

  constructor(initial: S) {
    this.#state = initial;
  }

  get(): S {
    return this.#state;
  }

  /** Replaces the state by what the function makes of it. The same object means that nothing changed. */
  set(update: Update<S>): void {
    const previous = this.#state;
    const next = update(previous);
    if (next === previous) return;
    this.#state = next;
    if (this.#batch > 0) this.#before ??= previous;
    else this.#notify(previous);
  }

  batch(work: () => void): void {
    this.#batch++;
    try {
      work();
    } finally {
      if (--this.#batch === 0 && this.#before) {
        const before = this.#before;
        this.#before = null;
        this.#notify(before);
      }
    }
  }

  subscribe(listener: Listener<S>): Unsubscribe {
    this.#listeners.add(listener);
    return () => {
      this.#listeners.delete(listener);
    };
  }

  select<T>(selector: (state: S) => T, equal: Equality<T> = Object.is): Readable<T> {
    return new Selection(this, selector, equal);
  }

  #notify(previous: S): void {
    for (const listener of [...this.#listeners]) listener(this.#state, previous);
  }
}

class Selection<S, T> implements Readable<T> {
  private last?: { input: S; output: T };

  constructor(
    private readonly source: Readable<S>,
    private readonly selector: (state: S) => T,
    private readonly equal: Equality<T>,
  ) {}

  get(): T {
    const input = this.source.get();
    if (this.last?.input === input) return this.last.output;
    let output = this.selector(input);
    if (this.last && this.equal(this.last.output, output)) output = this.last.output;
    this.last = { input, output };
    return output;
  }

  subscribe(listener: Listener<T>): Unsubscribe {
    let current = this.get();
    return this.source.subscribe(() => {
      const next = this.get();
      if (this.equal(current, next)) return;
      const previous = current;
      current = next;
      listener(next, previous);
    });
  }
}

/** A value that follows several others. */
export class Combination<T> implements Readable<T> {
  constructor(private readonly sources: readonly ((update: () => void) => Unsubscribe)[], readonly get: () => T) {}

  subscribe(listener: Listener<T>): Unsubscribe {
    let current = this.get();
    const update = () => {
      const previous = current;
      current = this.get();
      if (!Object.is(previous, current)) listener(current, previous);
    };
    const stops = this.sources.map((subscribe) => subscribe(update));
    return () => stops.forEach((stop) => stop());
  }
}

export const combine = <A, B, T>(a: Readable<A>, b: Readable<B>, project: (a: A, b: B) => T): Readable<T> =>
  new Combination([(f) => a.subscribe(f), (f) => b.subscribe(f)], () => project(a.get(), b.get()));

export const combine3 = <A, B, C, T>(a: Readable<A>, b: Readable<B>, c: Readable<C>, project: (a: A, b: B, c: C) => T): Readable<T> =>
  new Combination([(f) => a.subscribe(f), (f) => b.subscribe(f), (f) => c.subscribe(f)], () => project(a.get(), b.get(), c.get()));
