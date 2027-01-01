import { combine, combine3, sameItems, Store } from "./store";

interface Todo { readonly id: number; readonly title: string; readonly done: boolean }
interface State { todos: readonly Todo[]; filter: "all" | "open"; user: string | null }

const store = new Store<State>({ todos: [], filter: "all", user: null });
const log: string[] = [];
let runs = 0;

const open = store.select((state) => {
  runs++;
  return state.todos.filter((todo) => !todo.done);
}, sameItems);
const count = store.select((state) => state.todos.length);
const user = store.select(({ user }) => user ?? "nobody");

const stops = [
  store.subscribe((state, previous) => log.push(`state ${previous.todos.length}->${state.todos.length}`)),
  open.subscribe((now, before) => log.push(`open ${before.length}->${now.length}`)),
  count.subscribe((now) => log.push(`count ${now}`)),
  user.subscribe((now, before) => log.push(`user ${before}->${now}`)),
];
const flush = (label: string) => console.log(label, log.length > 0 ? log.splice(0).join(" | ") : "-");

const add = (title: string) =>
  store.set((state) => ({ ...state, todos: [...state.todos, { id: state.todos.length + 1, title, done: false }] }));
const toggle = (id: number) =>
  store.set((state) => ({ ...state, todos: state.todos.map((todo) => (todo.id === id ? { ...todo, done: !todo.done } : todo)) }));

const setUser = (user: string | null) => store.set((state) => (state.user === user ? state : { ...state, user }));

add("write");
flush("add");
add("test");
toggle(1);
flush("toggle");
setUser("ann");
flush("user");
setUser("ann");
flush("same");
store.batch(() => {
  add("ship");
  add("rest");
  store.set((state) => ({ ...state, filter: "open" }));
});
flush("batch");

const before = open.get();
store.set((state) => ({ ...state, filter: "all" }));
console.log(before === open.get(), open.get().map((todo) => todo.title).join(), runs);

const title = combine3(user, count, store, (name, n, { filter }) => `${name} has ${n} (${filter})`);
console.log(title.get());
const stop = title.subscribe((now, old) => log.push(`${old} => ${now}`));
setUser(null);
flush("combined");
stop();
const both = combine(user, count, (name, n) => name.length + n);
const quit = both.subscribe((now, old) => log.push(`${old} => ${now}`));
add("four");
setUser("bo");
flush("both");
quit();
stops.forEach((end) => end());
add("quiet");
flush("stopped");
console.log(sameItems([NaN, 1], [NaN, 1]), sameItems([1, 2], [1, 3]), count.get());
