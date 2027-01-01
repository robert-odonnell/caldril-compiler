import { checkRange } from "./monoid.ts";
import type { Group, Idempotent } from "./monoid.ts";

/** A Fenwick tree: slot i combines the values of the lowbit(i) positions that end at i. */
export class Fenwick<T> {
  readonly length: number;
  private readonly group: Group<T>;
  private readonly slots: T[];

  constructor(group: Group<T>, values: ReadonlyArray<T>) {
    this.group = group;
    this.length = values.length;
    this.slots = values.slice();
    for (let i = 1; i <= this.length; i++) {
      const parent = i + (i & -i);
      if (parent <= this.length) this.slots[parent - 1] = group.combine(this.slots[parent - 1], this.slots[i - 1]);
    }
  }

  /** Combines a change into the value at an index. */
  add(index: number, change: T): void {
    checkRange(index, index + 1, this.length);
    for (let i = index + 1; i <= this.length; i += i & -i) {
      this.slots[i - 1] = this.group.combine(this.slots[i - 1], change);
    }
  }

  /** The first `count` values combined. */
  prefix(count: number): T {
    checkRange(0, count, this.length);
    let total = this.group.identity;
    for (let i = count; i > 0; i -= i & -i) total = this.group.combine(total, this.slots[i - 1]);
    return total;
  }

  range(from: number, to: number): T {
    checkRange(from, to, this.length);
    return this.group.combine(this.prefix(to), this.group.invert(this.prefix(from)));
  }

  set(index: number, value: T): void {
    this.add(index, this.group.combine(value, this.group.invert(this.range(index, index + 1))));
  }
}

/** Answers range queries over fixed values in two lookups: row k holds every range of 2^k values. */
export class SparseTable<T> {
  readonly length: number;
  private readonly monoid: Idempotent<T>;
  private readonly rows: T[][] = [];

  constructor(monoid: Idempotent<T>, values: ReadonlyArray<T>) {
    this.monoid = monoid;
    this.length = values.length;
    this.rows.push(values.slice());
    for (let width = 2; width <= this.length; width *= 2) {
      const below = this.rows[this.rows.length - 1];
      const row: T[] = [];
      for (let i = 0; i + width <= this.length; i++) row.push(monoid.combine(below[i], below[i + width / 2]));
      this.rows.push(row);
    }
  }

  get cells(): number {
    return this.rows.reduce((count, row) => count + row.length, 0);
  }

  query(from: number, to: number): T {
    checkRange(from, to, this.length);
    if (from === to) return this.monoid.identity;
    const level = 31 - Math.clz32(to - from);
    const row = this.rows[level];
    return this.monoid.combine(row[from], row[to - (1 << level)]);
  }
}
