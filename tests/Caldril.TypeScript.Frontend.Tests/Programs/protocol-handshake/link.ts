import { describe } from "./segment.ts";
import type { Outgoing, Segment } from "./segment.ts";

// What the link does to one segment.
export type Fault =
  | { readonly kind: "pass" }
  | { readonly kind: "drop" }
  | { readonly kind: "duplicate" }
  | { readonly kind: "delay"; readonly ticks: number };

// Decides the fate of the n-th segment sent in a direction ("A>B"), counting from 1.
export type FaultPlan = (direction: string, ordinal: number) => Fault;

// Faults drawn from a Lehmer generator (its products stay below 2^53). The three rates are the
// parts per thousand of the segments that are lost, duplicated and delayed.
export function random(seed: number, loss: number, duplication: number, delay: number): FaultPlan {
  let state = seed;
  const next = (): number => {
    state = (state * 48271) % 2147483647;
    return state;
  };
  return () => {
    const roll = next() % 1000;
    if (roll < loss) return { kind: "drop" };
    if (roll < loss + duplication) return { kind: "duplicate" };
    if (roll < loss + duplication + delay) return { kind: "delay", ticks: 2 + (next() % 3) };
    return { kind: "pass" };
  };
}

interface InFlight {
  readonly at: number;
  readonly segment: Segment;
}

export class Link {
  readonly trace: string[] = [];
  sent = 0;
  dropped = 0;
  duplicated = 0;
  delayed = 0;
  private readonly plan: FaultPlan;
  private readonly latency: number;
  private readonly ordinals = new Map<string, number>();
  private flying: InFlight[] = [];

  constructor(plan: FaultPlan, latency: number) {
    this.plan = plan;
    this.latency = latency;
  }

  transmit(outgoing: Outgoing, now: number): void {
    const segment = outgoing.segment;
    const direction = `${segment.source}>${segment.target}`;
    const ordinal = (this.ordinals.get(direction) ?? 0) + 1;
    this.ordinals.set(direction, ordinal);
    this.sent++;
    const note = this.apply(this.plan(direction, ordinal), segment, now + this.latency);
    const again = outgoing.retransmission ? "  (retransmission)" : "";
    this.trace.push(`t=${String(now).padStart(2)} ${direction} ${describe(segment)}${again}${note}`);
  }

  // Puts the segment on the wire as the fault says, and gives the trace's note about it.
  private apply(fault: Fault, segment: Segment, arrival: number): string {
    switch (fault.kind) {
      case "pass":
        this.schedule(segment, arrival);
        return "";
      case "drop":
        this.dropped++;
        return "  << lost";
      case "duplicate":
        this.duplicated++;
        this.schedule(segment, arrival);
        this.schedule(segment, arrival + 1);
        return "  << duplicated";
      case "delay":
        this.delayed++;
        this.schedule(segment, arrival + fault.ticks);
        return `  << delayed ${fault.ticks}`;
      default: {
        const unreachable: never = fault;
        return unreachable;
      }
    }
  }

  private schedule(segment: Segment, at: number): void {
    this.flying.push({ at, segment });
  }

  // The segments that arrive at `now`, in the order they were put on the wire (the sort is stable).
  arrivals(now: number): Segment[] {
    const due = this.flying.filter((entry) => entry.at <= now);
    this.flying = this.flying.filter((entry) => entry.at > now);
    due.sort((a, b) => a.at - b.at);
    return due.map((entry) => entry.segment);
  }
}
