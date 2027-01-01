import type { EventBase, EventStore } from "./store.ts";

export interface Decider<S, C, E extends EventBase> {
  readonly name: string;
  readonly initial: S;
  evolve(state: S, event: E): S;
  decide(state: S, command: C): E | E[];
}

export interface Snapshot<S> {
  readonly state: S;
  readonly version: number;
}

export class Repository<S, C, E extends EventBase> {
  private readonly snapshots = new Map<string, Snapshot<S>>();

  constructor(private readonly store: EventStore<E>, private readonly decider: Decider<S, C, E>, private readonly snapshotEvery = 3) {}

  load(id: string): Snapshot<S> {
    const { name, initial } = this.decider;
    const start = this.snapshots.get(id) ?? { state: initial, version: 0 };
    return this.store.read(`${name}-${id}`, start.version).reduce<Snapshot<S>>(
      ({ state }, { event, version }) => ({ state: this.decider.evolve(state, event), version }),
      start,
    );
  }

  execute(id: string, command: C, expected?: number): Snapshot<S> {
    const { state, version } = this.load(id);
    const decided = this.decider.decide(state, command);
    const events = Array.isArray(decided) ? decided : [decided];
    const next = this.store.append(`${this.decider.name}-${id}`, expected ?? version, ...events);
    const snapshot = { state: events.reduce((s, e) => this.decider.evolve(s, e), state), version: next };
    if (Math.floor(next / this.snapshotEvery) > Math.floor(version / this.snapshotEvery)) this.snapshots.set(id, snapshot);
    return snapshot;
  }

  hasSnapshot = (id: string) => this.snapshots.has(id);
}
