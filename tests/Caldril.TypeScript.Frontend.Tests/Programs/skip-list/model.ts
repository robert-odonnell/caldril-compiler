import { LcgLevels } from "./levels.ts";
import { SkipListMap } from "./skiplist.ts";
import type { Comparator } from "./skiplist.ts";

/** The reference: keys kept in a sorted array, found by binary search, moved by splice. */
export class SortedArrayModel<K, V> {
  private readonly keys: K[] = [];
  private readonly values: V[] = [];
  private readonly compare: Comparator<K>;

  constructor(compare: Comparator<K>) {
    this.compare = compare;
  }

  get size(): number {
    return this.keys.length;
  }

  /** The index of the first key not before `key`: also the number of keys before it. */
  rank(key: K): number {
    let low = 0;
    let high = this.keys.length;
    while (low < high) {
      const middle = (low + high) >> 1;
      if (this.compare(this.keys[middle], key) < 0) {
        low = middle + 1;
      } else {
        high = middle;
      }
    }
    return low;
  }

  private holds(index: number, key: K): boolean {
    return index < this.keys.length && this.compare(this.keys[index], key) === 0;
  }

  set(key: K, value: V): boolean {
    const index = this.rank(key);
    if (this.holds(index, key)) {
      this.values[index] = value;
      return false;
    }
    this.keys.splice(index, 0, key);
    this.values.splice(index, 0, value);
    return true;
  }

  delete(key: K): boolean {
    const index = this.rank(key);
    if (!this.holds(index, key)) {
      return false;
    }
    this.keys.splice(index, 1);
    this.values.splice(index, 1);
    return true;
  }

  get(key: K): V | undefined {
    const index = this.rank(key);
    return this.holds(index, key) ? this.values[index] : undefined;
  }

  keyAt(index: number): K | undefined {
    return this.keys.at(index);
  }

  floorKey(key: K): K | undefined {
    const index = this.rank(key);
    return this.holds(index, key) ? key : index > 0 ? this.keys[index - 1] : undefined;
  }

  keysBetween(low: K, high: K): K[] {
    return this.keys.filter((key) => this.compare(low, key) <= 0 && this.compare(key, high) <= 0);
  }
}

export interface ComparisonReport {
  readonly sets: number;
  readonly deletes: number;
  readonly lookups: number;
  readonly rankSelects: number;
  readonly ranges: number;
  readonly finalSize: number;
  readonly mismatches: number;
  readonly histogram: readonly number[];
}

/**
 * Applies the same generated operations to a skip list and to the sorted-array model, with keys
 * made from small integers by `makeKey`, and counts every answer on which the two differ.
 */
export function compareWithModel<K>(steps: number, seed: number, universe: number, makeKey: (n: number) => K, compare: Comparator<K>): ComparisonReport {
  const list = new SkipListMap<K, number>(compare, new LcgLevels(seed, 12));
  const model = new SortedArrayModel<K, number>(compare);
  let state = seed;
  const draw = (bound: number): number => {
    state = (state * 48271) % 2147483647;
    return state % bound;
  };
  const sameKey = (a: K | undefined, b: K | undefined): boolean =>
    a === undefined || b === undefined ? a === undefined && b === undefined : compare(a, b) === 0;
  const counts = { sets: 0, deletes: 0, lookups: 0, rankSelects: 0, ranges: 0 };
  let mismatches = 0;
  const expect = (agrees: boolean): void => {
    mismatches += agrees ? 0 : 1;
  };

  for (let step = 0; step < steps; step++) {
    const roll = draw(100);
    const key = makeKey(draw(universe));
    if (roll < 40) {
      expect(list.set(key, step) === model.set(key, step));
      counts.sets += 1;
    } else if (roll < 58) {
      expect(list.delete(key) === model.delete(key));
      counts.deletes += 1;
    } else if (roll < 80) {
      expect(list.get(key) === model.get(key) && list.has(key) === (model.get(key) !== undefined));
      expect(sameKey(list.floor(key)?.key, model.floorKey(key)));
      expect(sameKey(list.ceiling(key)?.key, model.keyAt(model.rank(key))));
      counts.lookups += 1;
    } else if (roll < 92) {
      expect(list.rank(key) === model.rank(key));
      if (model.size > 0) {
        const index = draw(model.size);
        expect(sameKey(list.select(index).key, model.keyAt(index)));
      }
      counts.rankSelects += 1;
    } else {
      const other = makeKey(draw(universe));
      const [low, high] = compare(key, other) <= 0 ? [key, other] : [other, key];
      const scanned: K[] = [];
      const visited = list.range(low, high, (found) => scanned.push(found));
      const expected = model.keysBetween(low, high);
      expect(visited === expected.length && scanned.every((k, i) => sameKey(k, expected.at(i))));
      counts.ranges += 1;
    }
    expect(list.size === model.size);
    if (step % 100 === 99) {
      expect(list.checkInvariants().length === 0);
    }
  }
  const keys = list.keys();
  expect(keys.length === model.size && keys.every((k, i) => sameKey(k, model.keyAt(i))));
  return { ...counts, finalSize: list.size, mismatches, histogram: list.levelHistogram() };
}
