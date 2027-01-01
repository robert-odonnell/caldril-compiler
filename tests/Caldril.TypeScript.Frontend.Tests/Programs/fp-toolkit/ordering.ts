function compareKeys(a: number | string, b: number | string): number {
  if (typeof a === "number" && typeof b === "number") {
    return a < b ? -1 : a > b ? 1 : 0;
  }
  if (typeof a === "string" && typeof b === "string") {
    return a < b ? -1 : a > b ? 1 : 0;
  }
  return typeof a === "number" ? -1 : 1; // Never mixed in practice: numbers first if they are.
}

/** A comparator that can be refined and turned round. */
export class Ordering<T> {
  readonly compare: (a: T, b: T) => number;

  constructor(compare: (a: T, b: T) => number) {
    this.compare = compare;
  }

  /** Breaks this ordering's ties with another one. */
  then(next: Ordering<T>): Ordering<T> {
    return new Ordering<T>((a, b) => {
      const first = this.compare(a, b);
      return first !== 0 ? first : next.compare(a, b);
    });
  }

  thenBy<K extends number | string>(key: (item: T) => K): Ordering<T> {
    return this.then(comparing(key));
  }

  reversed(): Ordering<T> {
    return new Ordering<T>((a, b) => this.compare(b, a));
  }

  /** A sorted copy. The sort is stable, so ties keep their order. */
  sort(items: readonly T[]): T[] {
    return [...items].sort(this.compare);
  }

  isSorted(items: readonly T[]): boolean {
    return items.every((item, index) => index === 0 || this.compare(items[index - 1], item) <= 0);
  }
}

/** Orders items by a number or a string taken from each. */
export function comparing<T, K extends number | string>(key: (item: T) => K): Ordering<T> {
  return new Ordering<T>((a, b) => compareKeys(key(a), key(b)));
}
