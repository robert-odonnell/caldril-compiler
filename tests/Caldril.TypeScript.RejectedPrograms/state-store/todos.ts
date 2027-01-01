import { combine, createSlice } from "Store/slice.ts";

export interface Todo {
  readonly id: number;
  readonly text: string;
  readonly done: boolean;
}

export type Filter = "all" | "open" | "done";

export type TodoAction =
  | { type: "todo/added"; text: string }
  | { type: "todo/toggled"; id: number }
  | { type: "todo/cleared" }
  | { type: "filter/changed"; filter: Filter };

export interface TodoState {
  readonly nextId: number;
  readonly items: readonly Todo[];
}

const initial: TodoState = { nextId: 1, items: [] };

export const todos = createSlice<TodoState, TodoAction>("todos", initial, {
  "todo/added": ({ nextId, items }, { text }) => ({ nextId: nextId + 1, items: [...items, { id: nextId, text, done: false }] }),
  "todo/toggled": (state, { id }) => ({
    ...state,
    items: state.items.map(item => (item.id === id ? { ...item, done: !item.done } : item)),
  }),
  "todo/cleared": state => (state.items.some(item => item.done) ? { ...state, items: state.items.filter(item => !item.done) } : state),
});

export const filter = createSlice<Filter, TodoAction>("filter", "all", {
  "filter/changed": (_, action) => action.filter,
});

export const root = combine<TodoAction, { todos: typeof todos; filter: typeof filter }>({ todos, filter });
