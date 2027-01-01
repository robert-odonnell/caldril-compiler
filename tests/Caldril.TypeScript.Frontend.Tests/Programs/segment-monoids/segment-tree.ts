import { checkRange } from "./monoid.ts";
import type { Monoid } from "./monoid.ts";

/** A complete binary tree over the values: node i combines nodes 2i and 2i+1, the leaves start at `base`. */
export class SegmentTree<T> {
  readonly length: number;
  private readonly monoid: Monoid<T>;
  private readonly base: number;
  private readonly nodes: T[] = [];

  constructor(monoid: Monoid<T>, values: ReadonlyArray<T>) {
    this.monoid = monoid;
    this.length = values.length;
    let base = 1;
    while (base < values.length) base *= 2;
    this.base = base;
    for (let i = 0; i < base; i++) this.nodes.push(monoid.identity);
    for (let i = 0; i < base; i++) this.nodes.push(i < values.length ? values[i] : monoid.identity);
    for (let i = base - 1; i >= 1; i--) this.nodes[i] = monoid.combine(this.nodes[2 * i], this.nodes[2 * i + 1]);
  }

  get total(): T {
    return this.nodes[1];
  }

  get(index: number): T {
    checkRange(index, index + 1, this.length);
    return this.nodes[this.base + index];
  }

  set(index: number, value: T): void {
    checkRange(index, index + 1, this.length);
    let node = this.base + index;
    this.nodes[node] = value;
    for (node >>= 1; node >= 1; node >>= 1) {
      this.nodes[node] = this.monoid.combine(this.nodes[2 * node], this.nodes[2 * node + 1]);
    }
  }

  update(index: number, change: (old: T) => T): void {
    this.set(index, change(this.get(index)));
  }

  /** Combines the values from `from` up to `to`, in order, in O(log n) steps. */
  query(from: number, to: number): T {
    checkRange(from, to, this.length);
    let left = this.monoid.identity;
    let right = this.monoid.identity;
    let low = from + this.base;
    let high = to + this.base;
    while (low < high) {
      if (low % 2 === 1) left = this.monoid.combine(left, this.nodes[low++]);
      if (high % 2 === 1) right = this.monoid.combine(this.nodes[--high], right);
      low >>= 1;
      high >>= 1;
    }
    return this.monoid.combine(left, right);
  }

  /**
   * The largest `to` for which accept(query(from, to)) holds, found by walking down the tree.
   * The test must accept the identity and stay false once a longer range has failed it.
   */
  extend(from: number, accept: (combined: T) => boolean): number {
    checkRange(from, this.length, this.length);
    if (from === this.length) return from;
    let node = from + this.base;
    let combined = this.monoid.identity;
    do {
      while (node % 2 === 0) node >>= 1;
      if (!accept(this.monoid.combine(combined, this.nodes[node]))) {
        while (node < this.base) {
          node *= 2;
          const wider = this.monoid.combine(combined, this.nodes[node]);
          if (accept(wider)) {
            combined = wider;
            node++;
          }
        }
        return node - this.base;
      }
      combined = this.monoid.combine(combined, this.nodes[node]);
      node++;
    } while ((node & -node) !== node);
    return this.length;
  }

  toArray(): T[] {
    return this.nodes.slice(this.base, this.base + this.length);
  }
}
