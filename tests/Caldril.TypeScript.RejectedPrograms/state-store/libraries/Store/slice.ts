export interface Action<Type extends string = string> {
  readonly type: Type;
}

export type Reducer<S, A extends Action> = (state: S, action: A) => S;

type Cases<S, A extends Action> = { [Type in A["type"]]?: (state: S, action: Extract<A, { type: Type }>) => S };

export interface Slice<S, A extends Action> {
  readonly name: string;
  readonly initial: S;
  readonly reducer: Reducer<S, A>;
}

export function createSlice<S, A extends Action>(name: string, initial: S, cases: Cases<S, A>): Slice<S, A> {
  return {
    name,
    initial,
    reducer(state, action) {
      const handle = cases[action.type as A["type"]] as Reducer<S, A> | undefined;
      return handle ? handle(state, action) : state;
    },
  };
}

type SliceState<T> = T extends Slice<infer S, any> ? S : never;
export type StateOf<M extends Record<string, Slice<any, any>>> = { readonly [K in keyof M]: SliceState<M[K]> };

export function combine<A extends Action, M extends Record<string, Slice<any, A>>>(slices: M): Slice<StateOf<M>, A> {
  const entries = Object.entries(slices);
  return {
    name: entries.map(([key]) => key).join("+"),
    initial: Object.fromEntries(entries.map(([key, slice]) => [key, slice.initial])) as StateOf<M>,
    reducer: (state, action) => {
      let changed = false;
      const next: Record<string, unknown> = {};
      for (const [key, slice] of entries) {
        const before = (state as Record<string, unknown>)[key];
        next[key] = slice.reducer(before, action);
        changed ||= next[key] !== before;
      }
      return changed ? (next as StateOf<M>) : state;
    },
  };
}
