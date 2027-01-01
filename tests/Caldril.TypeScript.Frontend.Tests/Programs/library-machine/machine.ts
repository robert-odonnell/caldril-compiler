/** One line of the table: in `from`, the event `on` leads to `to`. A line without a guard always applies. */
export interface Transition<State extends string, Event extends string, Context> {
  readonly from: State;
  readonly on: Event;
  readonly to: State;
  readonly guard?: (context: Context) => boolean;
  readonly action?: (context: Context) => void;
}

/** What happens when a state is entered or left. */
export interface StateHooks<State extends string, Context> {
  readonly state: State;
  readonly entry?: (context: Context) => void;
  readonly exit?: (context: Context) => void;
}

export interface MachineConfig<State extends string, Event extends string, Context> {
  readonly id: string;
  readonly initial: State;
  readonly table: readonly Transition<State, Event, Context>[];
  readonly hooks?: readonly StateHooks<State, Context>[];
}

export class InvalidTransitionError extends Error {
  constructor(readonly state: string, readonly event: string) {
    super(`No transition for "${event}" in state "${state}"`);
    this.name = "InvalidTransitionError";
  }
}

export interface Change<State extends string, Event extends string> {
  readonly from: State;
  readonly to: State;
  readonly event: Event;
}

export class Machine<State extends string, Event extends string, Context> {
  private current: State;
  private readonly watchers = new Set<(change: Change<State, Event>) => void>();
  private readonly hooks = new Map<State, StateHooks<State, Context>>();
  readonly history: Change<State, Event>[] = [];

  constructor(readonly config: MachineConfig<State, Event, Context>, readonly context: Context) {
    this.current = config.initial;
    for (const hook of config.hooks ?? []) this.hooks.set(hook.state, hook);
    this.hooks.get(config.initial)?.entry?.(context);
  }

  get state(): State {
    return this.current;
  }

  /** Whether no event leads out of the state. */
  get done(): boolean {
    return !this.config.table.some((line) => line.from === this.current);
  }

  matches(...states: State[]): boolean {
    return states.includes(this.current);
  }

  can(event: Event): boolean {
    return this.pick(event) !== undefined;
  }

  events(): Event[] {
    const all = new Set(this.config.table.filter((line) => line.from === this.current).map((line) => line.on));
    return [...all].filter((event) => this.can(event));
  }

  send(event: Event): State {
    const found = this.pick(event);
    if (found === undefined) throw new InvalidTransitionError(this.current, event);
    const change = { from: this.current, to: found.to, event };
    if (change.to !== change.from) this.hooks.get(change.from)?.exit?.(this.context);
    found.action?.(this.context);
    this.current = change.to;
    if (change.to !== change.from) this.hooks.get(change.to)?.entry?.(this.context);
    this.history.push(change);
    for (const watch of this.watchers) watch(change);
    return change.to;
  }

  subscribe(watch: (change: Change<State, Event>) => void): { unsubscribe(): void } {
    this.watchers.add(watch);
    return { unsubscribe: () => void this.watchers.delete(watch) };
  }

  private pick(event: Event): Transition<State, Event, Context> | undefined {
    return this.config.table.find((line) => line.from === this.current && line.on === event && (line.guard?.(this.context) ?? true));
  }
}

/** Every state that can be reached from the first one. */
export function reachable<State extends string, Event extends string, Context>(config: MachineConfig<State, Event, Context>): Set<State> {
  const seen = new Set<State>([config.initial]);
  for (const state of seen) {
    for (const line of config.table) if (line.from === state) seen.add(line.to);
  }
  return seen;
}
