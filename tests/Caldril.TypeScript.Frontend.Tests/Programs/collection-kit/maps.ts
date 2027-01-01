import { DuplicateValueError } from "./shared.ts";
import type { Show } from "./shared.ts";

/** A map from a key to several distinct values, kept in the order they were added. */
export class MultiMap<K, V> {
  private readonly buckets = new Map<K, V[]>();
  private total = 0;

  /** The number of key and value pairs. */
  get size(): number {
    return this.total;
  }

  get keyCount(): number {
    return this.buckets.size;
  }

  /** Adds a pair. Returns false when the key already has that value. */
  add(key: K, value: V): boolean {
    const bucket = this.buckets.get(key);
    if (bucket === undefined) {
      this.buckets.set(key, [value]);
    } else if (bucket.includes(value)) {
      return false;
    } else {
      bucket.push(value);
    }
    this.total += 1;
    return true;
  }

  get(key: K): readonly V[] {
    return this.buckets.get(key) ?? [];
  }

  has(key: K, value: V): boolean {
    return this.get(key).includes(value);
  }

  remove(key: K, value: V): boolean {
    const bucket = this.buckets.get(key);
    const index = bucket === undefined ? -1 : bucket.indexOf(value);
    if (bucket === undefined || index < 0) {
      return false;
    }
    bucket.splice(index, 1);
    if (bucket.length === 0) {
      this.buckets.delete(key); // An empty bucket is never kept: a key present has values.
    }
    this.total -= 1;
    return true;
  }

  /** Removes a key with all its values and returns them. */
  removeAll(key: K): V[] {
    const bucket = this.buckets.get(key) ?? [];
    this.buckets.delete(key);
    this.total -= bucket.length;
    return bucket;
  }

  keys(): K[] {
    return [...this.buckets.keys()];
  }

  forEach(visit: (key: K, value: V) => void): void {
    for (const [key, bucket] of this.buckets) {
      for (const value of bucket) {
        visit(key, value);
      }
    }
  }

  /** The same pairs seen from the values. */
  invert(): MultiMap<V, K> {
    const inverted = new MultiMap<V, K>();
    this.forEach((key, value) => inverted.add(value, key));
    return inverted;
  }

  /** No bucket is empty and the pair count is the sum of the buckets. */
  isConsistent(): boolean {
    let pairs = 0;
    for (const bucket of this.buckets.values()) {
      if (bucket.length === 0) {
        return false;
      }
      pairs += bucket.length;
    }
    return pairs === this.total;
  }
}

/** A one-to-one map that can be read in both directions. */
export class BiMap<K, V> {
  private readonly forward = new Map<K, V>();
  private readonly backward = new Map<V, K>();
  private readonly showKey: Show<K>;
  private readonly showValue: Show<V>;

  constructor(showKey: Show<K>, showValue: Show<V>) {
    this.showKey = showKey;
    this.showValue = showValue;
  }

  get size(): number {
    return this.forward.size;
  }

  /** Maps a key to a value, releasing the key's old value. A value another key holds is refused. */
  set(key: K, value: V): void {
    const holder = this.backward.get(value);
    if (holder !== undefined && holder !== key) {
      throw new DuplicateValueError(this.showKey(key), this.showValue(value), this.showKey(holder));
    }
    this.deleteKey(key);
    this.forward.set(key, value);
    this.backward.set(value, key);
  }

  /** Like `set`, but takes the value away from the key that holds it, and returns that key. */
  force(key: K, value: V): K | undefined {
    const holder = this.backward.get(value);
    const evicted = holder !== undefined && holder !== key ? holder : undefined;
    if (evicted !== undefined) {
      this.deleteKey(evicted);
    }
    this.set(key, value);
    return evicted;
  }

  get(key: K): V | undefined {
    return this.forward.get(key);
  }

  keyOf(value: V): K | undefined {
    return this.backward.get(value);
  }

  deleteKey(key: K): boolean {
    const value = this.forward.get(key);
    if (value === undefined) {
      return false;
    }
    this.backward.delete(value);
    return this.forward.delete(key);
  }

  /** Both directions have the same size and every pair leads back to itself. */
  isConsistent(): boolean {
    let roundTrips = this.forward.size === this.backward.size;
    for (const [key, value] of this.forward) {
      roundTrips = roundTrips && this.backward.get(value) === key;
    }
    return roundTrips;
  }
}

/** A map that makes a missing value with a factory the first time its key is read. */
export class DefaultMap<K, V> {
  private readonly entries = new Map<K, V>();
  private readonly factory: (key: K) => V;
  private made = 0;

  constructor(factory: (key: K) => V) {
    this.factory = factory;
  }

  get size(): number {
    return this.entries.size;
  }

  /** How many values the factory has made. */
  get created(): number {
    return this.made;
  }

  get(key: K): V {
    const existing = this.entries.get(key);
    if (existing !== undefined) {
      return existing;
    }
    const value = this.factory(key);
    this.made += 1;
    this.entries.set(key, value);
    return value;
  }

  /** Reads without creating. */
  peek(key: K): V | undefined {
    return this.entries.get(key);
  }
}
