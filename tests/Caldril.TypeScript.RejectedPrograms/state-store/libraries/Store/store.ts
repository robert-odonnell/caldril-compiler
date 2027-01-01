import type { Action, Reducer, Slice } from "./slice.ts";

export type Listener<S> = (state: S, previous: S) => void;
export type Selector<S, R> = (state: S) => R;
export type Middleware<S, A extends Action> = (store: Store<S, A>) => (next: (action: A) => void) => (action: A) => void;

export class Store<S, A extends Action> {
  #state: S;
  #reducer: Reducer<S, A>;
  #listeners = new Set<Listener<S>>();
  #dispatch: (action: A) => void;

  constructor(slice: Slice<S, A>, ...middleware: Middleware<S, A>[]) {
    this.#state = slice.initial;
    this.#reducer = slice.reducer;
    this.#dispatch = middleware.reduceRight<(action: A) => void>((next, layer) => layer(this)(next), action => this.#apply(action));
  }

  get state(): S {
    return this.#state;
  }

  #apply(action: A): void {
    const previous = this.#state;
    this.#state = this.#reducer(previous, action);
    if (this.#state !== previous) for (const listener of [...this.#listeners]) listener(this.#state, previous);
  }

  dispatch<T extends A>(action: T): T {
    this.#dispatch(action);
    return action;
  }

  subscribe(listener: Listener<S>): () => void {
    this.#listeners.add(listener);
    return () => void this.#listeners.delete(listener);
  }

  watch<R>(select: Selector<S, R>, onChange: (value: R, previous: R) => void): () => void {
    return this.subscribe((state, previous) => {
      const [now, before] = [select(state), select(previous)];
      if (!Object.is(now, before)) onChange(now, before);
    });
  }
}

export function createSelector<S, A, R>(first: Selector<S, A>, project: (a: A) => R): Selector<S, R>;
export function createSelector<S, A, B, R>(first: Selector<S, A>, second: Selector<S, B>, project: (a: A, b: B) => R): Selector<S, R>;
export function createSelector<S>(...args: ((...values: any[]) => unknown)[]): Selector<S, unknown> {
  const project = args.at(-1)!;
  const inputs = args.slice(0, -1);
  let last: { values: unknown[]; result: unknown } | null = null;
  return state => {
    const values = inputs.map(input => input(state));
    if (last === null || values.some((value, i) => value !== last!.values[i])) last = { values, result: project(...values) };
    return last.result;
  };
}
