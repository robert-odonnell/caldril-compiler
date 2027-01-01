export type Direction = "asc" | "desc";
export type Sortable = string | number | null | undefined;

export interface Group<K, T> {
  readonly key: K;
  readonly items: readonly T[];
}

function compare(a: Sortable, b: Sortable): number {
  if (a === b) return 0;
  if (a === undefined || a === null) return 1;
  if (b === undefined || b === null) return -1;
  if (typeof a === "string" && typeof b === "string") return a < b ? -1 : 1;
  return Number(a) < Number(b) ? -1 : 1;
}

/** Tests for `where`: `where(has((e) => e.salary, between(65, 90)))`. */
export const has = <T, V>(read: (item: T) => V, test: (value: V) => boolean) => (item: T): boolean => test(read(item));
export const oneOf = <V>(...values: V[]) => (value: V): boolean => values.includes(value);
export const between = (low: number, high: number) => (value: number): boolean => value >= low && value < high;

/** A query over any iterable. Nothing runs until the result is read, and every read runs it again. */
export class Query<T> implements Iterable<T> {
  readonly #source: () => Iterable<T>;

  protected constructor(source: () => Iterable<T>) {
    this.#source = source;
  }

  static from<T>(items: Iterable<T>): Query<T> {
    return new Query(() => items);
  }

  static range(start: number, end = Infinity, step = 1): Query<number> {
    return new Query(function* () {
      for (let n = start; n < end; n += step) yield n;
    });
  }

  [Symbol.iterator](): Iterator<T> {
    return this.#source()[Symbol.iterator]();
  }

  where(test: (item: T) => boolean): Query<T> {
    return this.#then(function* (items) {
      for (const item of items) if (test(item)) yield item;
    });
  }

  /** The items that the function gives something for, as what it gives. */
  pick<U>(choose: (item: T) => U | undefined): Query<U> {
    return this.#then(function* (items) {
      for (const item of items) {
        const chosen = choose(item);
        if (chosen !== undefined) yield chosen;
      }
    });
  }

  select<U>(project: (item: T, index: number) => U): Query<U> {
    return this.#then(function* (items) {
      let index = 0;
      for (const item of items) yield project(item, index++);
    });
  }

  orderBy(read: (item: T) => Sortable, direction: Direction = "asc"): Query<T> {
    const sign = direction === "asc" ? 1 : -1;
    return this.#then((items) => [...items].sort((a, b) => sign * compare(read(a), read(b))));
  }

  groupBy<K>(key: (item: T) => K): Query<Group<K, T>> {
    return this.#then(function* (items) {
      const groups = new Map<K, T[]>();
      for (const item of items) {
        const k = key(item);
        const group = groups.get(k);
        if (group) group.push(item);
        else groups.set(k, [item]);
      }
      for (const [k, members] of [...groups]) {
        yield { key: k, items: members };
      }
    });
  }

  join<U, K, R>(others: Iterable<U>, key: (item: T) => K, otherKey: (other: U) => K, merge: (item: T, other: U) => R): Query<R> {
    return this.#then(function* (items) {
      const index = new Map<K, U[]>();
      for (const other of others) {
        const k = otherKey(other);
        index.set(k, [...(index.get(k) ?? []), other]);
      }
      for (const item of items) for (const other of index.get(key(item)) ?? []) yield merge(item, other);
    });
  }

  skip(count: number): Query<T> {
    return this.#then(function* (items) {
      for (const item of items) if (count-- <= 0) yield item;
    });
  }

  take(count: number): Query<T> {
    return this.#then(function* (items) {
      if (count <= 0) return;
      let taken = 0;
      for (const item of items) {
        yield item;
        if (++taken === count) return;
      }
    });
  }

  distinct(key: (item: T) => unknown = (item) => item): Query<T> {
    return this.#then(function* (items) {
      const seen = new Set<unknown>();
      for (const item of items) {
        const k = key(item);
        if (!seen.has(k)) {
          seen.add(k);
          yield item;
        }
      }
    });
  }

  first(): T | undefined {
    for (const item of this) return item;
    return undefined;
  }

  count(): number {
    let count = 0;
    for (const _ of this) count++;
    return count;
  }

  toArray(): T[] {
    return [...this];
  }

  toMap<K>(key: (item: T) => K): Map<K, T> {
    return new Map(this.toArray().map((item) => [key(item), item] as const));
  }

  #then<U>(step: (items: Iterable<T>) => Iterable<U>): Query<U> {
    return new Query(() => step(this));
  }
}

export const from = Query.from;
export const sum = <T>(read: (item: T) => number) => (items: Iterable<T>): number => {
  let total = 0;
  for (const item of items) total += read(item);
  return total;
};
export const max = <T>(read: (item: T) => number) => (items: Iterable<T>): number => {
  let most = -Infinity;
  for (const item of items) most = Math.max(most, read(item));
  return most;
};
