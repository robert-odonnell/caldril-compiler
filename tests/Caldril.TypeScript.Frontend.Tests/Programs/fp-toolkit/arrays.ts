export class ArgumentError extends Error {
  readonly argument: string;

  constructor(argument: string, message: string) {
    super(message);
    this.name = "ArgumentError";
    this.argument = argument;
  }
}

/** Splits into the items the predicate accepts and the ones it rejects, each in order. */
export function partition<T>(items: readonly T[], accept: (item: T) => boolean): [T[], T[]] {
  const accepted: T[] = [];
  const rejected: T[] = [];
  for (const item of items) {
    (accept(item) ? accepted : rejected).push(item);
  }
  return [accepted, rejected];
}

/** Groups by a key. Groups appear in the order their first item does. */
export function groupBy<T, K>(items: readonly T[], key: (item: T) => K): Map<K, T[]> {
  const groups = new Map<K, T[]>();
  for (const item of items) {
    const k = key(item);
    const group = groups.get(k);
    if (group === undefined) {
      groups.set(k, [item]);
    } else {
      group.push(item);
    }
  }
  return groups;
}

/** Pairs items by position, stopping at the end of the shorter array. */
export function zip<A, B>(left: readonly A[], right: readonly B[]): [A, B][] {
  const pairs: [A, B][] = [];
  for (let i = 0; i < Math.min(left.length, right.length); i++) {
    pairs.push([left[i], right[i]]);
  }
  return pairs;
}

export function unzip<A, B>(pairs: readonly [A, B][]): [A[], B[]] {
  return [pairs.map((pair) => pair[0]), pairs.map((pair) => pair[1])];
}

/** Consecutive pieces of `size` items; the last one may be shorter. */
export function chunk<T>(items: readonly T[], size: number): T[][] {
  if (!Number.isInteger(size) || size < 1) {
    throw new ArgumentError("size", `chunk size must be a positive whole number, not ${size}`);
  }
  const chunks: T[][] = [];
  for (let start = 0; start < items.length; start += size) {
    chunks.push(items.slice(start, start + size));
  }
  return chunks;
}

/** A fold that keeps every intermediate state: one per item, the seed itself left out. */
export function scan<T, S>(items: readonly T[], seed: S, step: (state: S, item: T) => S): S[] {
  const states: S[] = [];
  let state = seed;
  for (const item of items) {
    state = step(state, item);
    states.push(state);
  }
  return states;
}

/** The first item for each key. */
export function uniqueBy<T, K>(items: readonly T[], key: (item: T) => K): T[] {
  const seen = new Set<K>();
  return items.filter((item) => {
    const k = key(item);
    if (seen.has(k)) {
      return false;
    }
    seen.add(k);
    return true;
  });
}

export function sumBy<T>(items: readonly T[], amount: (item: T) => number): number {
  return items.reduce((sum, item) => sum + amount(item), 0);
}
