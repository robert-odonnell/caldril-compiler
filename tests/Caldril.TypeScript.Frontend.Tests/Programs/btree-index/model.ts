import type { Comparator } from "./btree.ts";

/** The reference the tree is checked against: a sorted array of entries, searched by halving. */
export class SortedModel<K, V> {
  private readonly rows: [K, V][] = [];
  private readonly compare: Comparator<K>;

  constructor(compare: Comparator<K>) {
    this.compare = compare;
  }

  get size(): number {
    return this.rows.length;
  }

  private position(key: K): number {
    let low = 0;
    let high = this.rows.length;
    while (low < high) {
      const middle = (low + high) >> 1;
      if (this.compare(this.rows[middle][0], key) < 0) low = middle + 1;
      else high = middle;
    }
    return low;
  }

  private holds(at: number, key: K): boolean {
    return at < this.rows.length && this.compare(this.rows[at][0], key) === 0;
  }

  set(key: K, value: V): boolean {
    const at = this.position(key);
    const fresh = !this.holds(at, key);
    this.rows.splice(at, fresh ? 0 : 1, [key, value]);
    return fresh;
  }

  delete(key: K): boolean {
    const at = this.position(key);
    if (!this.holds(at, key)) return false;
    this.rows.splice(at, 1);
    return true;
  }

  get(key: K): V | undefined {
    const at = this.position(key);
    return this.holds(at, key) ? this.rows[at][1] : undefined;
  }

  ceiling(key: K): [K, V] | undefined {
    return this.rows.at(this.position(key));
  }

  range(low: K, high: K): [K, V][] {
    return this.rows.slice(this.position(low), this.position(high));
  }

  entries(): ReadonlyArray<[K, V]> {
    return this.rows;
  }
}

/** Lehmer's minimal standard generator: states stay below 2^31, products below 2^47. */
export class Lcg {
  private state: number;

  constructor(seed: number) {
    this.state = (seed % 2147483646) + 1;
  }

  next(): number {
    this.state = (this.state * 48271) % 2147483647;
    return this.state;
  }

  below(limit: number): number {
    return this.next() % limit;
  }
}
