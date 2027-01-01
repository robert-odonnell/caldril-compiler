/** One row of a machine's table: in state `from`, event `on` leads to `to`. */
export interface Transition<S, E extends { readonly type: string }, C> {
  readonly from: S;
  readonly on: E["type"];
  readonly to: S;
  /** The row applies only when the guard holds; a row without a guard always applies. */
  readonly guard?: (context: C, event: E) => boolean;
  /** Runs before the state changes. */
  readonly action?: (context: C, event: E) => void;
}

export class MachineError extends Error {
  readonly state: string;
  readonly event: string;

  constructor(name: string, message: string, state: string, event: string) {
    super(message);
    this.name = name;
    this.state = state;
    this.event = event;
  }
}

/** The current state has no row at all for the event. */
export class InvalidEventError extends MachineError {
  constructor(state: string, event: string) {
    super("InvalidEventError", `'${event}' is not possible in state ${state}`, state, event);
  }
}

/** The state has rows for the event, but no guard let it through. */
export class GuardRejectedError extends MachineError {
  constructor(state: string, event: string) {
    super("GuardRejectedError", `no guard allows '${event}' in state ${state}`, state, event);
  }
}

export type Observer<S, E> = (from: S, to: S, event: E) => void;

/**
 * A table-driven state machine over states `S`, events `E` (told apart by `type`) and a
 * context `C` that guards read and actions change. Rows are tried in the order of the table.
 */
export class StateMachine<S extends string, E extends { readonly type: string }, C> {
  readonly context: C;
  private current: S;
  private readonly table: ReadonlyArray<Transition<S, E, C>>;
  private readonly visited: S[];
  private readonly observers: Array<Observer<S, E>> = [];

  constructor(initial: S, context: C, table: ReadonlyArray<Transition<S, E, C>>) {
    this.current = initial;
    this.context = context;
    this.table = table;
    this.visited = [initial];
  }

  get state(): S {
    return this.current;
  }

  /** Every state the machine has been in, in order; a row that stays in its state adds nothing. */
  get path(): ReadonlyArray<S> {
    return this.visited;
  }

  /** The event types that have a row in the current state. */
  get enabled(): Array<E["type"]> {
    const types: Array<E["type"]> = [];
    for (const row of this.table) {
      if (row.from === this.current && !types.includes(row.on)) {
        types.push(row.on);
      }
    }
    return types;
  }

  subscribe(observer: Observer<S, E>): void {
    this.observers.push(observer);
  }

  send(event: E): S {
    const rows = this.table.filter((row) => row.from === this.current && row.on === event.type);
    if (rows.length === 0) {
      throw new InvalidEventError(this.current, event.type);
    }
    const row = rows.find((candidate) => candidate.guard === undefined || candidate.guard(this.context, event));
    if (row === undefined) {
      throw new GuardRejectedError(this.current, event.type);
    }
    const from = this.current;
    row.action?.(this.context, event);
    this.current = row.to;
    if (row.to !== from) {
      this.visited.push(row.to);
    }
    for (const observer of this.observers) {
      observer(from, row.to, event);
    }
    return row.to;
  }
}
