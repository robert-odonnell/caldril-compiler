// An event emitter typed by a map from event names to payloads: `on("joined", ...)`
// receives exactly the payload declared for "joined", and emitting a misspelt event
// or a wrong payload does not compile.

export type Listener<P> = (payload: P) => void;

export type Unsubscribe = () => void;

interface Registration<P> {
  readonly listener: Listener<P>;
  readonly once: boolean;
  readonly priority: number;
  readonly order: number;
}

export type Registrations<Events> = { [K in keyof Events]: Registration<Events[K]>[] };

export class Emitter<Events extends Record<string, unknown>> {
  private readonly active = new Set<keyof Events>();
  private readonly counts = new Map<keyof Events, number>();
  private registered = 0;
  private errorHandler: ((event: keyof Events, error: unknown) => void) | undefined;

  constructor(private readonly registrations: Registrations<Events>) {}

  private list<K extends keyof Events>(event: K): Registration<Events[K]>[] {
    return this.registrations[event];
  }

  private add<K extends keyof Events>(event: K, listener: Listener<Events[K]>, once: boolean, priority: number): Unsubscribe {
    this.active.add(event);
    const registration: Registration<Events[K]> = { listener, once, priority, order: this.registered++ };
    const list = this.list(event);
    // Higher priority first; equal priorities keep registration order.
    let at = list.length;
    while (at > 0 && list[at - 1].priority < priority) {
      at--;
    }
    list.splice(at, 0, registration);
    return () => {
      const index = list.indexOf(registration);
      if (index >= 0) {
        list.splice(index, 1);
      }
    };
  }

  on<K extends keyof Events>(event: K, listener: Listener<Events[K]>, priority: number = 0): Unsubscribe {
    return this.add(event, listener, false, priority);
  }

  once<K extends keyof Events>(event: K, listener: Listener<Events[K]>): Unsubscribe {
    return this.add(event, listener, true, 0);
  }

  off<K extends keyof Events>(event: K, listener: Listener<Events[K]>): boolean {
    const list = this.list(event);
    const index = list.findIndex((registration) => registration.listener === listener);
    if (index < 0) {
      return false;
    }
    list.splice(index, 1);
    return true;
  }

  onError(handler: (event: keyof Events, error: unknown) => void): void {
    this.errorHandler = handler;
  }

  // Calls the listeners registered when the emit began; returns how many ran.
  emit<K extends keyof Events>(event: K, payload: Events[K]): number {
    this.counts.set(event, (this.counts.get(event) ?? 0) + 1);
    const list = this.list(event);
    const snapshot = list.slice();
    let called = 0;
    for (const registration of snapshot) {
      if (!list.includes(registration)) {
        continue;
      }
      if (registration.once) {
        list.splice(list.indexOf(registration), 1);
      }
      try {
        registration.listener(payload);
      } catch (error) {
        if (this.errorHandler === undefined) {
          throw error;
        }
        this.errorHandler(event, error);
      }
      called++;
    }
    return called;
  }

  listenerCount<K extends keyof Events>(event: K): number {
    return this.list(event).length;
  }

  emitted<K extends keyof Events>(event: K): number {
    return this.counts.get(event) ?? 0;
  }

  clear<K extends keyof Events>(event?: K): void {
    if (event === undefined) {
      for (const key of this.active) {
        const list = this.list(key);
        list.splice(0, list.length);
      }
      this.active.clear();
    } else {
      const list = this.list(event);
      list.splice(0, list.length);
    }
  }
}

// Collects the payloads of one event, for tests and logs.
export function record<Events extends Record<string, unknown>, K extends keyof Events>(
  emitter: Emitter<Events>,
  event: K,
): { readonly payloads: Events[K][]; readonly stop: Unsubscribe } {
  const payloads: Events[K][] = [];
  const stop = emitter.on(event, (payload) => {
    payloads.push(payload);
  });
  return { payloads, stop };
}

// Re-emits one event of `source` on `target` after transforming the payload.
export function forward<A extends Record<string, unknown>, B extends Record<string, unknown>, KA extends keyof A, KB extends keyof B>(
  source: Emitter<A>,
  from: KA,
  target: Emitter<B>,
  to: KB,
  transform: (payload: A[KA]) => B[KB],
): Unsubscribe {
  return source.on(from, (payload) => {
    target.emit(to, transform(payload));
  });
}
