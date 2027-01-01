// A simulated network: states travel as messages that can be delivered late, in any order,
// more than once, or lost to a partition.
import type { VectorClock } from "./clock.ts";
import type { Cart, Replica } from "./replica.ts";

export class NetworkError extends Error {
  readonly what: "replica" | "message";
  readonly subject: string;

  constructor(what: "replica" | "message", subject: string) {
    super(`no ${what} ${subject}`);
    this.name = "NetworkError";
    this.what = what;
    this.subject = subject;
  }
}

export interface Message {
  readonly id: number;
  readonly from: string;
  readonly to: string;
  readonly clock: VectorClock;
  readonly state: Cart;
}

export class Network {
  private readonly replicas = new Map<string, Replica>();
  private readonly inFlight = new Map<number, Message>();
  private readonly blocked = new Set<string>(); // "A>B" for every link a partition cuts
  private nextId = 1;
  lost = 0;

  join(replica: Replica): void {
    this.replicas.set(replica.id, replica);
  }

  replica(id: string): Replica {
    const found = this.replicas.get(id);
    if (found === undefined) {
      throw new NetworkError("replica", id);
    }
    return found;
  }

  // Cuts every link between the named replicas and all the others.
  isolate(side: readonly string[]): void {
    for (const outside of this.replicas.keys()) {
      for (const inside of side) {
        if (!side.includes(outside)) {
          this.blocked.add(`${inside}>${outside}`).add(`${outside}>${inside}`);
        }
      }
    }
  }

  heal(): void {
    this.blocked.clear();
  }

  get pending(): number[] {
    return Array.from(this.inFlight.keys());
  }

  // Queues the sender's present state for the receiver and returns the message's id, or
  // undefined when a partition swallowed it.
  send(from: string, to: string): number | undefined {
    const sender = this.replica(from);
    this.replica(to);
    if (this.blocked.has(`${from}>${to}`)) {
      this.lost++;
      return undefined;
    }
    const id = this.nextId++;
    this.inFlight.set(id, { id, from, to, clock: sender.clock, state: sender.state });
    return id;
  }

  // Delivers a queued message and says what the receiver made of it. With `again` the
  // message stays queued, as on a network that delivers twice.
  deliver(id: number, again: boolean = false): string {
    const message = this.inFlight.get(id);
    if (message === undefined) {
      throw new NetworkError("message", `m${id}`);
    }
    if (!again) {
      this.inFlight.delete(id);
    }
    const relation = this.replica(message.to).receive(message.clock, message.state);
    const effect = relation === "before" || relation === "equal" ? "ignored" : "merged";
    return `m${id} ${message.from}>${message.to} ${message.clock.describe()} is ${relation}: ${effect}`;
  }
}
