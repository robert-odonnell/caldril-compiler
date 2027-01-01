// Vector clocks: one counter per replica, ordering states by what each has seen.
import { countsText, mergeMax, sumCounts } from "./crdt.ts";
import type { Crdt } from "./crdt.ts";

export type Ordering = "before" | "after" | "concurrent" | "equal";

export class VectorClock implements Crdt<VectorClock> {
  private readonly ticks: ReadonlyMap<string, number>;

  constructor(ticks: ReadonlyMap<string, number> = new Map()) {
    this.ticks = ticks;
  }

  // The number of events this clock has seen, on any replica. It grows along every causal
  // path, so it can stamp writes: a later write always carries a larger total.
  get total(): number {
    return sumCounts(this.ticks);
  }

  tick(replica: string): VectorClock {
    const next = new Map(this.ticks);
    next.set(replica, (next.get(replica) ?? 0) + 1);
    return new VectorClock(next);
  }

  merge(other: VectorClock): VectorClock {
    return new VectorClock(mergeMax(this.ticks, other.ticks));
  }

  // "before": everything this clock has seen the other has too, and the other has seen more.
  compare(other: VectorClock): Ordering {
    let behind = false;
    let ahead = false;
    for (const replica of new Set([...this.ticks.keys(), ...other.ticks.keys()])) {
      const mine = this.ticks.get(replica) ?? 0;
      const theirs = other.ticks.get(replica) ?? 0;
      behind = behind || mine < theirs;
      ahead = ahead || mine > theirs;
    }
    if (behind) {
      return ahead ? "concurrent" : "before";
    }
    return ahead ? "after" : "equal";
  }

  equals(other: VectorClock): boolean {
    return this.compare(other) === "equal";
  }

  describe(): string {
    return `<${countsText(this.ticks)}>`;
  }
}
