import { apply, available, CommandRejected, decide, EMPTY, replay } from "./account.ts";
import type { AccountState, Command } from "./account.ts";
import type { AccountEvent, EventType, Recorded } from "./events.ts";

export class ConcurrencyError extends Error {
  readonly expected: number;
  readonly actual: number;

  constructor(accountId: string, expected: number, actual: number) {
    super(accountId + " is at version " + String(actual) + ", not " + String(expected));
    this.name = "ConcurrencyError";
    this.expected = expected;
    this.actual = actual;
  }
}

interface Snapshot {
  readonly version: number;
  readonly state: AccountState;
}

export class EventStore {
  private readonly log: Recorded[] = [];
  private readonly streams = new Map<string, Recorded[]>();
  private readonly snapshots = new Map<string, Snapshot>();
  private readonly subscribers: ((recorded: Recorded) => void)[] = [];
  private nextTransfer = 1;
  private readonly snapshotEvery: number;
  eventsReplayed = 0;

  constructor(snapshotEvery: number) {
    this.snapshotEvery = snapshotEvery;
  }

  subscribe(subscriber: (recorded: Recorded) => void): void {
    this.subscribers.push(subscriber);
  }

  version(accountId: string): number {
    return this.streams.get(accountId)?.length ?? 0;
  }

  stream(accountId: string): readonly Recorded[] {
    return this.streams.get(accountId) ?? [];
  }

  all(): readonly Recorded[] {
    return this.log;
  }

  private append(accountId: string, expectedVersion: number, events: readonly AccountEvent[]): void {
    let stream = this.streams.get(accountId);
    if (stream === undefined) {
      stream = [];
      this.streams.set(accountId, stream);
    }
    if (stream.length !== expectedVersion) {
      throw new ConcurrencyError(accountId, expectedVersion, stream.length);
    }
    for (const event of events) {
      const recorded: Recorded = {
        accountId,
        version: stream.length + 1,
        sequence: this.log.length + 1,
        event,
      };
      stream.push(recorded);
      this.log.push(recorded);
      for (const subscriber of this.subscribers) {
        subscriber(recorded);
      }
    }
    if (this.snapshotEvery > 0 && stream.length % this.snapshotEvery === 0) {
      this.snapshots.set(accountId, { version: stream.length, state: this.load(accountId) });
    }
  }

  // The current state: the latest snapshot plus the events after it.
  load(accountId: string): AccountState {
    const stream = this.stream(accountId);
    const snapshot = this.snapshots.get(accountId);
    const start = snapshot === undefined ? 0 : snapshot.version;
    const tail = stream.slice(start).map((recorded) => recorded.event);
    this.eventsReplayed += tail.length;
    return replay(tail, snapshot === undefined ? EMPTY : snapshot.state);
  }

  // The state as it was after `version` events, always from the beginning.
  loadAt(accountId: string, version: number): AccountState {
    let state = EMPTY;
    for (const recorded of this.stream(accountId)) {
      if (recorded.version > version) {
        break;
      }
      state = apply(state, recorded.event);
    }
    return state;
  }

  execute(accountId: string, command: Command, expectedVersion?: number): number {
    const current = this.version(accountId);
    const events = decide(this.load(accountId), command);
    this.append(accountId, expectedVersion ?? current, events);
    return events.length;
  }

  // Both accounts change or neither does: every check is made before any append.
  transfer(from: string, to: string, amount: number): number {
    if (from === to) {
      throw new CommandRejected("same-account", "a transfer needs two accounts");
    }
    if (!Number.isInteger(amount) || amount <= 0) {
      throw new CommandRejected("bad-amount", "an amount is a positive number of cents");
    }
    const source = this.load(from);
    const target = this.load(to);
    if (source.status !== "open") {
      throw new CommandRejected("source-" + source.status, "the source account is " + source.status);
    }
    if (target.status !== "open" && target.status !== "frozen") {
      throw new CommandRejected("target-" + target.status, "the target account is " + target.status);
    }
    if (amount > available(source)) {
      throw new CommandRejected("insufficient", "the source account cannot cover the transfer");
    }
    const transferId = this.nextTransfer++;
    this.append(from, this.version(from), [{ type: "transfer-out", amount, to, transferId }]);
    this.append(to, this.version(to), [{ type: "transfer-in", amount, from, transferId }]);
    return transferId;
  }

  countByType(): Map<EventType, number> {
    const counts = new Map<EventType, number>();
    for (const recorded of this.log) {
      counts.set(recorded.event.type, (counts.get(recorded.event.type) ?? 0) + 1);
    }
    return counts;
  }
}
