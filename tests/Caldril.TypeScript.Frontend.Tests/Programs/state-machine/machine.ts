export interface Transition<S extends string, E extends string> {
  from: S;
  event: E;
  to: S;
  guard?: () => boolean;
}

export class TransitionError extends Error {}

// A table-driven machine: the first transition from the current state for the event whose
// guard passes is taken.
export class StateMachine<S extends string, E extends string> {
  private current: S;
  private readonly visited: S[];
  private readonly listeners: ((from: S, to: S, event: E) => void)[] = [];

  constructor(
    initial: S,
    private readonly transitions: Transition<S, E>[],
  ) {
    this.current = initial;
    this.visited = [initial];
  }

  get state(): S {
    return this.current;
  }

  get path(): readonly S[] {
    return this.visited;
  }

  onTransition(listener: (from: S, to: S, event: E) => void): void {
    this.listeners.push(listener);
  }

  can(event: E): boolean {
    return this.transitions.some((t) => t.from === this.current && t.event === event && (t.guard === undefined || t.guard()));
  }

  available(): E[] {
    const events: E[] = [];
    for (const t of this.transitions) {
      if (t.from === this.current && !events.includes(t.event)) {
        events.push(t.event);
      }
    }
    return events;
  }

  send(event: E): S {
    for (const t of this.transitions) {
      if (t.from !== this.current || t.event !== event) {
        continue;
      }
      if (t.guard !== undefined && !t.guard()) {
        continue;
      }
      const from = this.current;
      this.current = t.to;
      this.visited.push(t.to);
      this.listeners.forEach((listener) => listener(from, t.to, event));
      return this.current;
    }
    throw new TransitionError(`cannot '${event}' while ${this.current}`);
  }
}
