import { CollectionError, CountUnderflowError } from "./shared.ts";
import type { Show } from "./shared.ts";

/** A bag: how many times each item was added. An item counted zero times is not kept. */
export class Counter<T> {
  private readonly counts = new Map<T, number>();
  private readonly show: Show<T>;
  private sum = 0;

  constructor(show: Show<T>, items: readonly T[] = []) {
    this.show = show;
    for (const item of items) {
      this.add(item);
    }
  }

  /** The number of items counted, repeats included. */
  get total(): number {
    return this.sum;
  }

  get distinct(): number {
    return this.counts.size;
  }

  count(item: T): number {
    return this.counts.get(item) ?? 0;
  }

  /** Counts an item `times` more and returns its new count. */
  add(item: T, times = 1): number {
    if (!Number.isInteger(times) || times < 1) {
      throw new CollectionError("Counter", `cannot add ${this.show(item)} ${times} times`);
    }
    const count = this.count(item) + times;
    this.counts.set(item, count);
    this.sum += times;
    return count;
  }

  remove(item: T, times = 1): number {
    const held = this.count(item);
    if (!Number.isInteger(times) || times < 1 || times > held) {
      throw new CountUnderflowError(this.show(item), held, times);
    }
    if (held === times) {
      this.counts.delete(item);
    } else {
      this.counts.set(item, held - times);
    }
    this.sum -= times;
    return held - times;
  }

  /** The items with the highest counts, highest first. Equal counts stay in first-seen order. */
  mostCommon(limit?: number): [T, number][] {
    const ranked = [...this.counts.entries()].sort((a, b) => b[1] - a[1]);
    return limit === undefined ? ranked : ranked.slice(0, limit);
  }

  /** Adds every count of another counter to this one. */
  absorb(other: Counter<T>): void {
    for (const [item, count] of other.counts) {
      this.add(item, count);
    }
  }
}
