import { undoable } from "Store/history.ts";
import { createSelector, Store, type Middleware } from "Store/store.ts";
import type { Action } from "Store/slice.ts";
import { root, type Filter, type Todo } from "./todos.ts";

const log: string[] = [];
function logger<S, A extends Action>(): Middleware<S, A> {
  return () => next => action => {
    log.push(action.type);
    next(action);
  };
}

const app = undoable(root, 3);
const store = new Store(app, logger());
type AppState = typeof app.initial;

let computed = 0;
const visible = createSelector(
  (state: AppState) => state.present.todos.items,
  (state: AppState) => state.present.filter,
  (items: readonly Todo[], filter: Filter) => {
    computed++;
    const tests: Record<Filter, (todo: Todo) => boolean> = { all: () => true, open: t => !t.done, done: t => t.done };
    return items.filter(tests[filter]);
  },
);
const counts = createSelector(visible, items => `${items.filter(t => t.done).length}/${items.length}`);

const show = (label: string) =>
  console.log(`${label}: [${visible(store.state).map(({ id, text, done }) => `${id}${done ? "x" : " "}${text}`).join(", ")}] ${counts(store.state)}`);

const stop = store.watch(state => state.present.filter, (now, before) => console.log(`  filter ${before} -> ${now}`));
let notified = 0;
store.subscribe(() => { notified++; });

for (const text of ["milk", "bread", "eggs"]) store.dispatch({ type: "todo/added", text });
const { id } = store.dispatch({ type: "todo/toggled", id: 2 });
show(`after ${id}`);
store.dispatch({ type: "filter/changed", filter: "open" });
show("open");
show("again");
store.dispatch({ type: "todo/cleared" });
store.dispatch({ type: "todo/cleared" });
show("cleared");
store.dispatch({ type: "history/undo" });
store.dispatch({ type: "history/undo" });
show("undone");
store.dispatch({ type: "history/redo" });
show("redone");
stop();
store.dispatch({ type: "history/jump", to: 0 });
store.dispatch({ type: "history/undo" });
show("start");
store.dispatch({ type: "todo/added", text: "tea" });
console.log(store.state.past.length, store.state.future.length, JSON.stringify(store.state.present));
console.log(computed, notified, app.name);

const totals = log.reduce<Record<string, number>>((all, type) => ({ ...all, [type]: (all[type] ?? 0) + 1 }), {});
for (const [type, count] of Object.entries(totals).sort(([a, x], [b, y]) => y - x || (a < b ? -1 : 1))) console.log(`${type.padEnd(16, ".")} ${count}`);
