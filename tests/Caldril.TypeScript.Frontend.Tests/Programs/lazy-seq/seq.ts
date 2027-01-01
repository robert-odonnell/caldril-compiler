/** What one pull answers: the next element, or the end. */
export type Step<T> = { readonly done: true } | { readonly done: false; readonly value: T };

/** One traversal in progress: every call answers the next step. */
export type Pull<T> = () => Step<T>;

const DONE: { readonly done: true } = { done: true };

export class SeqError extends Error {
  readonly operation: string;

  constructor(operation: string, problem: string) {
    super(problem);
    this.name = "SeqError";
    this.operation = operation;
  }
}

function wholeNumber(operation: string, what: string, value: number, least: number): void {
  if (!Number.isInteger(value) || value < least) {
    throw new SeqError(operation, `${what} must be a whole number of at least ${least}, got ${value}`);
  }
}

/**
 * A lazy sequence. It holds only a recipe: `start` begins a fresh traversal, and nothing is
 * computed until a terminal operation (toArray, first, reduce, ...) pulls elements through.
 */
export class Seq<T> {
  private readonly start: () => Pull<T>;

  constructor(start: () => Pull<T>) {
    this.start = start;
  }

  static from<T>(items: ReadonlyArray<T>): Seq<T> {
    return new Seq<T>(() => {
      let index = 0;
      return (): Step<T> => (index < items.length ? { done: false, value: items[index++] } : DONE);
    });
  }

  map<U>(transform: (value: T, index: number) => U): Seq<U> {
    return new Seq<U>(() => {
      const pull = this.start();
      let index = 0;
      return (): Step<U> => {
        const step = pull();
        return step.done ? DONE : { done: false, value: transform(step.value, index++) };
      };
    });
  }

  /** Keeps the results that are not undefined: a map and a filter in one pass. */
  collect<U>(transform: (value: T) => U | undefined): Seq<U> {
    return new Seq<U>(() => {
      const pull = this.start();
      return (): Step<U> => {
        for (;;) {
          const step = pull();
          if (step.done) return DONE;
          const value = transform(step.value);
          if (value !== undefined) return { done: false, value };
        }
      };
    });
  }

  filter(keep: (value: T) => boolean): Seq<T> {
    return new Seq<T>(() => {
      const pull = this.start();
      return (): Step<T> => {
        for (;;) {
          const step = pull();
          if (step.done || keep(step.value)) return step;
        }
      };
    });
  }

  /** Looks at every element that passes, without changing it. */
  tap(observe: (value: T) => void): Seq<T> {
    return this.filter((value) => {
      observe(value);
      return true;
    });
  }

  take(limit: number): Seq<T> {
    wholeNumber("take", "the limit", limit, 0);
    return new Seq<T>(() => {
      const pull = this.start();
      let left = limit;
      return (): Step<T> => (left-- > 0 ? pull() : DONE);
    });
  }

  takeWhile(keep: (value: T) => boolean): Seq<T> {
    return new Seq<T>(() => {
      const pull = this.start();
      let open = true;
      return (): Step<T> => {
        if (!open) return DONE;
        const step = pull();
        open = !step.done && keep(step.value);
        return open ? step : DONE;
      };
    });
  }

  drop(count: number): Seq<T> {
    wholeNumber("drop", "the count", count, 0);
    return new Seq<T>(() => {
      const pull = this.start();
      let left = count;
      return (): Step<T> => {
        while (left > 0) {
          left--;
          if (pull().done) return DONE;
        }
        return pull();
      };
    });
  }

  concat(next: Seq<T>): Seq<T> {
    return Seq.from([this, next]).flatMap((part) => part);
  }

  /** Pairs up two sequences and ends with the shorter one. */
  zip<U>(other: Seq<U>): Seq<[T, U]> {
    return new Seq<[T, U]>(() => {
      const left = this.start();
      const right = other.start();
      return (): Step<[T, U]> => {
        const a = left();
        if (a.done) return DONE;
        const b = right();
        return b.done ? DONE : { done: false, value: [a.value, b.value] };
      };
    });
  }

  /** Consecutive groups of `size` elements; the last group may be shorter. */
  chunk(size: number): Seq<T[]> {
    wholeNumber("chunk", "the size", size, 1);
    return new Seq<T[]>(() => {
      const pull = this.start();
      return (): Step<T[]> => {
        const group: T[] = [];
        while (group.length < size) {
          const step = pull();
          if (step.done) break;
          group.push(step.value);
        }
        return group.length === 0 ? DONE : { done: false, value: group };
      };
    });
  }

  /** Every run of `size` consecutive elements, each one step further than the last. */
  window(size: number): Seq<T[]> {
    wholeNumber("window", "the size", size, 1);
    return new Seq<T[]>(() => {
      const pull = this.start();
      let frame: T[] = [];
      return (): Step<T[]> => {
        frame = frame.slice(frame.length < size ? 0 : 1);
        while (frame.length < size) {
          const step = pull();
          if (step.done) return DONE;
          frame.push(step.value);
        }
        return { done: false, value: frame };
      };
    });
  }

  flatMap<U>(expand: (value: T) => Seq<U>): Seq<U> {
    return new Seq<U>(() => {
      const outer = this.start();
      let inner: Pull<U> | undefined = undefined;
      return (): Step<U> => {
        for (;;) {
          if (inner !== undefined) {
            const step = inner();
            if (!step.done) return step;
            inner = undefined;
          }
          const next = outer();
          if (next.done) return DONE;
          inner = expand(next.value).start();
        }
      };
    });
  }

  /** The running results of a fold: one element out for each element in. */
  scan<A>(seed: A, combine: (total: A, value: T) => A): Seq<A> {
    return new Seq<A>(() => {
      const pull = this.start();
      let total = seed;
      return (): Step<A> => {
        const step = pull();
        if (step.done) return DONE;
        total = combine(total, step.value);
        return { done: false, value: total };
      };
    });
  }

  /** Drops every element whose key has been seen before. */
  distinctBy<K>(keyOf: (value: T) => K): Seq<T> {
    return new Seq<T>(() => {
      const seen = new Set<K>();
      const fresh = this.filter((value) => {
        const key = keyOf(value);
        if (seen.has(key)) return false;
        seen.add(key);
        return true;
      });
      return fresh.start();
    });
  }

  distinct(): Seq<T> {
    return this.distinctBy((value) => value);
  }

  forEach(visit: (value: T) => void): void {
    const pull = this.start();
    for (let step = pull(); !step.done; step = pull()) visit(step.value);
  }

  toArray(): T[] {
    const items: T[] = [];
    this.forEach((value) => items.push(value));
    return items;
  }

  reduce<A>(seed: A, combine: (total: A, value: T) => A): A {
    let total = seed;
    this.forEach((value) => {
      total = combine(total, value);
    });
    return total;
  }

  count(): number {
    return this.reduce(0, (total) => total + 1);
  }

  /** The first element, pulling nothing more; undefined when there is none. */
  first(): T | undefined {
    const step = this.start()();
    return step.done ? undefined : step.value;
  }

  find(wanted: (value: T) => boolean): T | undefined {
    return this.filter(wanted).first();
  }

  last(): T | undefined {
    let found: T | undefined = undefined;
    this.forEach((value) => {
      found = value;
    });
    return found;
  }

  groupBy<K>(keyOf: (value: T) => K): Map<K, T[]> {
    const groups = new Map<K, T[]>();
    this.forEach((value) => {
      const key = keyOf(value);
      const group = groups.get(key);
      if (group === undefined) groups.set(key, [value]);
      else group.push(value);
    });
    return groups;
  }
}
