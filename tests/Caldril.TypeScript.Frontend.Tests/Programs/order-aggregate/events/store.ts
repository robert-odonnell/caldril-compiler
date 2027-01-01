export interface EventBase {
  readonly type: string;
}

export interface Recorded<E extends EventBase> {
  readonly stream: string;
  readonly version: number;
  readonly position: number;
  readonly event: E;
}

export class ConflictError extends Error {
  constructor(readonly stream: string, readonly expected: number, readonly actual: number) {
    super(`${stream} is at version ${actual}, not ${expected}`);
  }
}

export type Subscriber<E extends EventBase> = (recorded: Recorded<E>) => void;

export class EventStore<E extends EventBase> {
  readonly #streams = new Map<string, Recorded<E>[]>();
  readonly #all: Recorded<E>[] = [];
  readonly #subscribers = new Set<Subscriber<E>>();

  read(stream: string, from = 0): readonly Recorded<E>[] {
    return this.#streams.get(stream)?.slice(from) ?? [];
  }

  append(stream: string, expected: number, ...events: E[]): number {
    const recorded = this.#streams.get(stream) ?? [];
    if (recorded.length !== expected) throw new ConflictError(stream, expected, recorded.length);
    this.#streams.set(stream, recorded);
    for (const event of events) {
      const entry = { stream, version: recorded.length + 1, position: this.#all.length, event };
      recorded.push(entry);
      this.#all.push(entry);
      this.#subscribers.forEach(notify => notify(entry));
    }
    return recorded.length;
  }

  subscribe(subscriber: Subscriber<E>, { replay = false } = {}): () => void {
    if (replay) this.#all.forEach(entry => subscriber(entry));
    this.#subscribers.add(subscriber);
    return () => void this.#subscribers.delete(subscriber);
  }
}
