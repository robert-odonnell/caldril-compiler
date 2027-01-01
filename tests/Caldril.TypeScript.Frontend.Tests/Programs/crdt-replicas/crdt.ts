// State-based replicated data types. Every type has a merge that is commutative, associative
// and idempotent, so replicas that have seen the same updates agree whatever the order,
// grouping or repetition of the states they exchanged.

export interface Crdt<T extends Crdt<T>> {
  merge(other: T): T;
  equals(other: T): boolean;
  describe(): string;
}

export interface LawReport {
  readonly checks: number;
  readonly failures: number;
  readonly broken: string[]; // the laws that failed at least once
}

// Tries the three laws on every pair and triple of the sample states.
export function checkLaws<T extends Crdt<T>>(samples: readonly T[]): LawReport {
  let checks = 0;
  let failures = 0;
  const broken: string[] = [];
  const expect = (law: string, left: T, right: T): void => {
    checks++;
    if (!left.equals(right)) {
      failures++;
      if (!broken.includes(law)) {
        broken.push(law);
      }
    }
  };
  for (const a of samples) {
    expect("idempotence", a.merge(a), a);
    for (const b of samples) {
      expect("commutativity", a.merge(b), b.merge(a));
      expect("idempotence", a.merge(b).merge(b), a.merge(b));
      for (const c of samples) {
        expect("associativity", a.merge(b).merge(c), a.merge(b.merge(c)));
      }
    }
  }
  return { checks, failures, broken };
}

// Per-replica counts joined by taking the larger: the core of counters and vector clocks.
export function mergeMax(a: ReadonlyMap<string, number>, b: ReadonlyMap<string, number>): Map<string, number> {
  const merged = new Map(a);
  for (const [replica, count] of b) {
    merged.set(replica, Math.max(count, merged.get(replica) ?? 0));
  }
  return merged;
}

export function sumCounts(counts: ReadonlyMap<string, number>): number {
  let sum = 0;
  for (const count of counts.values()) {
    sum += count;
  }
  return sum;
}

// Counts in replica order, leaving out zeros, so equal states have equal text.
export function countsText(counts: ReadonlyMap<string, number>): string {
  const replicas = Array.from(counts.keys()).filter((replica) => (counts.get(replica) ?? 0) !== 0);
  return replicas.sort().map((replica) => `${replica}:${counts.get(replica) ?? 0}`).join(" ");
}

// A counter that only grows: each replica raises its own count, and the value is their sum.
export class GCounter implements Crdt<GCounter> {
  private readonly counts: ReadonlyMap<string, number>;

  constructor(counts: ReadonlyMap<string, number> = new Map()) {
    this.counts = counts;
  }

  get value(): number {
    return sumCounts(this.counts);
  }

  increment(replica: string, by: number = 1): GCounter {
    const next = new Map(this.counts);
    next.set(replica, (next.get(replica) ?? 0) + Math.max(0, by));
    return new GCounter(next);
  }

  merge(other: GCounter): GCounter {
    return new GCounter(mergeMax(this.counts, other.counts));
  }

  equals(other: GCounter): boolean {
    return countsText(this.counts) === countsText(other.counts);
  }

  describe(): string {
    return `${this.value} [${countsText(this.counts)}]`;
  }
}

// A counter that goes both ways: one growing counter of additions and one of subtractions.
export class PNCounter implements Crdt<PNCounter> {
  private readonly plus: GCounter;
  private readonly minus: GCounter;

  constructor(plus: GCounter = new GCounter(), minus: GCounter = new GCounter()) {
    this.plus = plus;
    this.minus = minus;
  }

  get value(): number {
    return this.plus.value - this.minus.value;
  }

  add(replica: string, delta: number): PNCounter {
    return delta >= 0
      ? new PNCounter(this.plus.increment(replica, delta), this.minus)
      : new PNCounter(this.plus, this.minus.increment(replica, -delta));
  }

  merge(other: PNCounter): PNCounter {
    return new PNCounter(this.plus.merge(other.plus), this.minus.merge(other.minus));
  }

  equals(other: PNCounter): boolean {
    return this.plus.equals(other.plus) && this.minus.equals(other.minus);
  }

  describe(): string {
    return `${this.value} (+${this.plus.value} -${this.minus.value})`;
  }
}

// A register where the write with the highest stamp wins; the writer's name breaks a tie.
export class LwwRegister<V extends string | number | boolean> implements Crdt<LwwRegister<V>> {
  readonly value: V;
  readonly stamp: number;
  readonly writer: string;

  constructor(value: V, stamp: number = 0, writer: string = "") {
    this.value = value;
    this.stamp = stamp;
    this.writer = writer;
  }

  // A write is a merge with the new value, so a write carrying an old stamp loses.
  set(value: V, stamp: number, writer: string): LwwRegister<V> {
    return this.merge(new LwwRegister(value, stamp, writer));
  }

  merge(other: LwwRegister<V>): LwwRegister<V> {
    const otherWins = other.stamp > this.stamp || (other.stamp === this.stamp && other.writer > this.writer);
    return otherWins ? other : this;
  }

  equals(other: LwwRegister<V>): boolean {
    return this.value === other.value && this.stamp === other.stamp && this.writer === other.writer;
  }

  describe(): string {
    return this.stamp === 0 ? `${this.value} (initial)` : `${this.value} (stamp ${this.stamp} by ${this.writer})`;
  }
}
