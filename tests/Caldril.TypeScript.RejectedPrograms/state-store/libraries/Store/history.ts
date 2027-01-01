import type { Action, Slice } from "./slice.ts";

export interface History<S> {
  readonly past: readonly S[];
  readonly present: S;
  readonly future: readonly S[];
}

export type HistoryAction = { type: "history/undo" } | { type: "history/redo" } | { type: "history/jump"; to: number };

function isHistory(action: Action): action is HistoryAction {
  return action.type.startsWith("history/");
}

export function undoable<S, A extends Action>(slice: Slice<S, A>, limit = 10): Slice<History<S>, A | HistoryAction> {
  return {
    ...slice,
    name: `undoable(${slice.name})`,
    initial: { past: [], present: slice.initial, future: [] },
    reducer(state, action) {
      const { past, present, future } = state;
      if (isHistory(action)) {
        switch (action.type) {
          case "history/undo": {
            if (past.length === 0) return state;
            return { past: past.slice(0, -1), present: past[past.length - 1]!, future: [present, ...future] };
          }
          case "history/redo": {
            const [next, ...rest] = future;
            return next === undefined ? state : { past: [...past, present], present: next, future: rest };
          }
          case "history/jump": {
            const all = [...past, present, ...future];
            const to = Math.max(0, Math.min(action.to, all.length - 1));
            return { past: all.slice(0, to), present: all[to]!, future: all.slice(to + 1) };
          }
        }
      }
      const next = slice.reducer(present, action as A);
      return next === present ? state : { past: [...past, present].slice(-limit), present: next, future: [] };
    },
  };
}
