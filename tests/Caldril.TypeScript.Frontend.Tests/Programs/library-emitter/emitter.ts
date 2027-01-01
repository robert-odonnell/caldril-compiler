/** A listener for one event, called with the event's arguments. */
export type Listener<Args extends readonly unknown[]> = (...args: Args) => void;

/** Every event an emitter has, with the tuple of its arguments. */
export type EventMap = Record<string, readonly unknown[]>;

/** Removes the listener it was returned for. */
export type Unsubscribe = () => void;

export interface EmitterOptions {
  /** Warn when one event has more listeners than this. 0 turns the warning off. */
  readonly maxListeners?: number;
  readonly onWarning?: (message: string) => void;
}

interface Entry<Args extends readonly unknown[]> {
  readonly listener: Listener<Args>;
  readonly once: boolean;
}

export class ListenerError extends Error {
  override readonly name = "ListenerError";
  readonly event: string;

  constructor(event: string, cause: unknown) {
    super(`A listener for "${event}" failed: ${cause instanceof Error ? cause.message : String(cause)}`, { cause });
    this.event = event;
  }
}

type Entries<Events extends EventMap> = { [K in keyof Events]?: Entry<Events[K]>[] };

export class Emitter<Events extends Record<string, readonly unknown[]>> {
  readonly #entries: Entries<Events> = {};
  readonly #options: Required<EmitterOptions>;
  readonly #counts = new Map<keyof Events, number>();
  #paused = false;
  #queue: (() => void)[] = [];

  constructor(options: EmitterOptions = {}) {
    this.#options = {
      maxListeners: options.maxListeners ?? 10,
      onWarning: options.onWarning ?? (() => {}),
    };
  }

  on<K extends keyof Events>(event: K, listener: Listener<Events[K]>): Unsubscribe {
    return this.#add(event, { listener, once: false });
  }

  once<K extends keyof Events>(event: K, listener: Listener<Events[K]>): Unsubscribe {
    return this.#add(event, { listener, once: true });
  }

  off<K extends keyof Events>(event: K, listener?: Listener<Events[K]>): this {
    if (listener === undefined) {
      return this.#replace(event, []);
    }
    const entries = this.#entries[event];
    const index = entries?.findIndex((entry) => entry.listener === listener) ?? -1;
    if (entries && index >= 0) {
      this.#replace(event, entries.filter((_, i) => i !== index));
    }
    return this;
  }

  /** Calls the listeners in the order they were added. Returns whether there were any. */
  emit<K extends keyof Events>(event: K, ...args: Events[K]): boolean {
    if (this.#paused) {
      this.#queue.push(() => this.emit(event, ...args));
      return this.listenerCount(event) > 0;
    }
    const entries = this.#entries[event];
    if (!entries || entries.length === 0) return false;
    this.#replace(event, entries.filter((entry) => !entry.once));
    for (const { listener } of entries) {
      try {
        listener(...args);
      } catch (error) {
        throw new ListenerError(String(event), error);
      }
    }
    return true;
  }

  listenerCount(event: keyof Events): number {
    return this.#counts.get(event) ?? 0;
  }

  eventNames(): (keyof Events)[] {
    return [...this.#counts.keys()].filter((name) => this.listenerCount(name) > 0);
  }

  pause(): void {
    this.#paused = true;
  }

  resume(): void {
    this.#paused = false;
    const queue = this.#queue;
    this.#queue = [];
    queue.forEach((send) => send());
  }

  /** Resolves with the arguments of the next time the event is emitted. */
  next<K extends keyof Events>(event: K): Promise<Events[K]> {
    return new Promise((resolve) => {
      this.once(event, (...args) => resolve(args));
    });
  }

  #add<K extends keyof Events>(event: K, entry: Entry<Events[K]>): Unsubscribe {
    const entries = (this.#entries[event] ??= []);
    entries.push(entry);
    this.#counts.set(event, entries.length);
    const { maxListeners, onWarning } = this.#options;
    if (maxListeners > 0 && entries.length > maxListeners) {
      onWarning(`"${String(event)}" has ${entries.length} listeners`);
    }
    return () => {
      this.#replace(event, (this.#entries[event] ?? []).filter((other) => other !== entry));
    };
  }

  #replace<K extends keyof Events>(event: K, entries: Entry<Events[K]>[]): this {
    this.#entries[event] = entries;
    this.#counts.set(event, entries.length);
    return this;
  }
}

/** Sends an event of one emitter to another as well. */
export function forward<Events extends EventMap, K extends keyof Events>(from: Emitter<Events>, to: Emitter<Events>, event: K): Unsubscribe {
  return from.on(event, (...args) => { to.emit(event, ...args); });
}
