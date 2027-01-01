import { checkIndex, EmptyCollectionError } from "./shared.ts";
import type { Comparator } from "./shared.ts";

/** A set kept as a sorted array: binary search to find, linear merges for the set algebra. */
export class OrderedSet<T> {
  private readonly items: T[] = [];
  private readonly compare: Comparator<T>;

  constructor(compare: Comparator<T>, items: readonly T[] = []) {
    this.compare = compare;
    for (const item of items) {
      this.add(item);
    }
  }

  get size(): number {
    return this.items.length;
  }

  /** The number of members that sort before `item`: where it is, or where it would go. */
  rank(item: T): number {
    let low = 0;
    let high = this.items.length;
    while (low < high) {
      const middle = (low + high) >> 1;
      if (this.compare(this.items[middle], item) < 0) {
        low = middle + 1;
      } else {
        high = middle;
      }
    }
    return low;
  }

  has(item: T): boolean {
    const index = this.rank(item);
    return index < this.items.length && this.compare(this.items[index], item) === 0;
  }

  add(item: T): boolean {
    if (this.has(item)) {
      return false;
    }
    this.items.splice(this.rank(item), 0, item);
    return true;
  }

  delete(item: T): boolean {
    if (!this.has(item)) {
      return false;
    }
    this.items.splice(this.rank(item), 1);
    return true;
  }

  at(index: number): T {
    checkIndex("OrderedSet", index, this.items.length);
    return this.items[index];
  }

  min(): T {
    if (this.items.length === 0) {
      throw new EmptyCollectionError("OrderedSet", "min");
    }
    return this.items[0];
  }

  max(): T {
    if (this.items.length === 0) {
      throw new EmptyCollectionError("OrderedSet", "max");
    }
    return this.items[this.items.length - 1];
  }

  toArray(): readonly T[] {
    return this.items;
  }

  /**
   * Walks both sorted arrays once and keeps a member according to where it was found:
   * only here, only in the other set, or in both.
   */
  private merge(other: OrderedSet<T>, onlyHere: boolean, onlyThere: boolean, both: boolean): OrderedSet<T> {
    const result = new OrderedSet<T>(this.compare);
    let i = 0;
    let j = 0;
    while (i < this.items.length || j < other.items.length) {
      const order = i >= this.items.length ? 1 : j >= other.items.length ? -1 : this.compare(this.items[i], other.items[j]);
      if (order < 0) {
        if (onlyHere) {
          result.items.push(this.items[i]);
        }
        i += 1;
      } else if (order > 0) {
        if (onlyThere) {
          result.items.push(other.items[j]);
        }
        j += 1;
      } else {
        if (both) {
          result.items.push(this.items[i]);
        }
        i += 1;
        j += 1;
      }
    }
    return result;
  }

  union(other: OrderedSet<T>): OrderedSet<T> {
    return this.merge(other, true, true, true);
  }

  intersection(other: OrderedSet<T>): OrderedSet<T> {
    return this.merge(other, false, false, true);
  }

  difference(other: OrderedSet<T>): OrderedSet<T> {
    return this.merge(other, true, false, false);
  }

  isSubsetOf(other: OrderedSet<T>): boolean {
    return this.difference(other).size === 0;
  }

  /** Strictly ascending: sorted, and no member twice. */
  isConsistent(): boolean {
    return this.items.every((item, index) => index === 0 || this.compare(this.items[index - 1], item) < 0);
  }
}
