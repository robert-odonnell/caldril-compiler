import { checkRange } from "./monoid.ts";
import type { Monoid } from "./monoid.ts";

/** How an update acts on the aggregate of a whole range, and how two updates merge into one. */
export interface Action<T, U> {
  readonly none: U;
  apply(aggregate: T, update: U): T;
  /** The single update that has the effect of `first` followed by `second`. */
  compose(first: U, second: U): U;
}

/**
 * A segment tree with range updates: an update that covers a node's whole range is applied to
 * the node's aggregate and parked there, and only pushed to the children when a later operation
 * has to look inside the range.
 */
export class LazySegmentTree<T, U> {
  readonly length: number;
  private readonly monoid: Monoid<T>;
  private readonly action: Action<T, U>;
  private readonly base: number;
  private readonly nodes: T[] = [];
  private readonly parked: U[] = [];
  pushes = 0;

  constructor(monoid: Monoid<T>, action: Action<T, U>, values: ReadonlyArray<T>) {
    this.monoid = monoid;
    this.action = action;
    this.length = values.length;
    let base = 1;
    while (base < values.length) base *= 2;
    this.base = base;
    for (let i = 0; i < 2 * base; i++) {
      this.nodes.push(i >= base && i - base < values.length ? values[i - base] : monoid.identity);
      this.parked.push(action.none);
    }
    for (let i = base - 1; i >= 1; i--) this.nodes[i] = monoid.combine(this.nodes[2 * i], this.nodes[2 * i + 1]);
  }

  update(from: number, to: number, change: U): void {
    checkRange(from, to, this.length);
    this.change(1, 0, this.base, from, to, change);
  }

  query(from: number, to: number): T {
    checkRange(from, to, this.length);
    return this.collect(1, 0, this.base, from, to);
  }

  private applyTo(node: number, update: U): void {
    this.nodes[node] = this.action.apply(this.nodes[node], update);
    this.parked[node] = this.action.compose(this.parked[node], update);
  }

  private pushDown(node: number): void {
    this.applyTo(2 * node, this.parked[node]);
    this.applyTo(2 * node + 1, this.parked[node]);
    this.parked[node] = this.action.none;
    this.pushes++;
  }

  private change(node: number, low: number, high: number, from: number, to: number, update: U): void {
    if (to <= low || high <= from) return;
    if (from <= low && high <= to) {
      this.applyTo(node, update);
      return;
    }
    this.pushDown(node);
    const middle = (low + high) >> 1;
    this.change(2 * node, low, middle, from, to, update);
    this.change(2 * node + 1, middle, high, from, to, update);
    this.nodes[node] = this.monoid.combine(this.nodes[2 * node], this.nodes[2 * node + 1]);
  }

  private collect(node: number, low: number, high: number, from: number, to: number): T {
    if (to <= low || high <= from) return this.monoid.identity;
    if (from <= low && high <= to) return this.nodes[node];
    this.pushDown(node);
    const middle = (low + high) >> 1;
    const left = this.collect(2 * node, low, middle, from, to);
    return this.monoid.combine(left, this.collect(2 * node + 1, middle, high, from, to));
  }
}

/** What the range-add tree keeps for a range: its sum, its minimum and how many values it spans. */
export interface Span {
  readonly sum: number;
  readonly min: number;
  readonly size: number;
}

export function spanOf(value: number): Span {
  return { sum: value, min: value, size: 1 };
}

export class SpanMonoid implements Monoid<Span> {
  readonly identity: Span = { sum: 0, min: Infinity, size: 0 };
  combine(a: Span, b: Span): Span {
    return { sum: a.sum + b.sum, min: Math.min(a.min, b.min), size: a.size + b.size };
  }
}

/** Adds a number to every value of a range. */
export class AddAction implements Action<Span, number> {
  readonly none: number = 0;
  apply(span: Span, amount: number): Span {
    return span.size === 0 ? span : { sum: span.sum + amount * span.size, min: span.min + amount, size: span.size };
  }
  compose(first: number, second: number): number {
    return first + second;
  }
}

/** Overwrites every value of a range; `undefined` means no pending assignment. */
export class AssignAction implements Action<Span, number | undefined> {
  readonly none: number | undefined = undefined;
  apply(span: Span, value: number | undefined): Span {
    return value === undefined || span.size === 0 ? span : { sum: value * span.size, min: value, size: span.size };
  }
  compose(first: number | undefined, second: number | undefined): number | undefined {
    return second ?? first;
  }
}
