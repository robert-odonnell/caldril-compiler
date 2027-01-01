//# A generic variable used in its own initializer
function build<T>(make: (self: () => T) => T): T {
  const value: T = make(() => value);
  return value;
}
const node = build<{ name: string; self: () => string }>((self) => ({ name: "root", self: () => self().name }));
console.log(node.self());
//= root

//# level 3 A closure called before its variable's value
function price(): number {
  const doubled = (): number => base * 2;
  const early = [doubled].map((f) => f());
  const base = 4;
  return early[0] + base;
}
console.log("start");
console.log(price());
//^ NullDeref

//# A closure over a later const, stored
function demo(): string {
  const actions = new Map<string, () => string>();
  actions.set("show", () => `<${label}>`);
  const label = "ready";
  const show = actions.get("show");
  return show === undefined ? "none" : show();
}
console.log(demo());
//= <ready>

//# Generic functions with different type parameter counts
type Choose = <T>(left: T, right: T) => T;
function second<A, B>(left: A, right: B): B {
  return right;
}
const choose: Choose = second;
console.log(choose(1, 2), choose("a", "b"));
//= 2 b

//# level 3 A generic function as an ordinary callback
function first<T>(items: T[]): T {
  return items[0];
}
function read(rows: number[][], take: (row: number[]) => number): string {
  return rows.map((row) => take(row)).join(" ");
}
console.log(read([[1, 2], [3]], first));
//= 1 3

//# level 3 A function expression with type parameters
const wrap = function <T>(value: T): T[] {
  return [value];
};
console.log(wrap(3)[0] + 1, wrap("a").length);
//= 4 1

//# An arrow implementing a generic function type
type Wrap = <T>(value: T) => T[];
const wrap: Wrap = (value) => [value];
const twice: Wrap = (value) => [value, value];
console.log(wrap(3).length, twice("a").join(""));
//= 1 aa

//# f<number> without a call
function pair<T>(left: T, right: T): T[] {
  return [left, right];
}
const numbers = pair<number>;
console.log(numbers(1, 2).join("+"));
//= 1+2

//# A stored generic function at narrower constraints
type Key = <T extends { id: number; name: string }>(item: T) => string;
function key<T extends { id: number }>(item: T): string {
  return `#${item.id}`;
}
const show: Key = key;
console.log(show({ id: 7, name: "Ann" }));
//= #7

//# Storing a generic matches(object, key, value)
interface Named { name: string }
function matches<E extends Named, K extends keyof E>(item: E, key: K, value: E[K]): boolean {
  return key === "name" && item.name === value;
}
const helpers = { matches };
const user = { name: "Ann", age: 41 };
console.log(helpers.matches(user, "name", "Ann"), helpers.matches(user, "age", 41));
//= true false

//# pipe with five type parameters, stored
function pipe<A, B, C, D, E>(a: A, f: (a: A) => B, g: (b: B) => C, h: (c: C) => D, i: (d: D) => E): E {
  return i(h(g(f(a))));
}
const tools = { pipe };
console.log(tools.pipe(2, (n) => n + 1, (n) => `n${n}`, (s) => s.length, (n) => n > 1));
//= true

//# Storing a generic function with an optional parameter
function first<T>(items: T[], fallback?: T): T | undefined {
  return items.length > 0 ? items[0] : fallback;
}
const helpers = { first };
console.log(helpers.first([1, 2]), helpers.first([], "none"), helpers.first<number>([]));
//= 1 none undefined

//# Storing a generic function with a default
function take<T>(items: T[], count: number = 2): T[] {
  return items.slice(0, count);
}
const helpers = { take };
console.log(helpers.take([1, 2, 3]).join(" "), helpers.take(["a", "b"], 1).join(" "));
//= 1 2 a

//# Storing a generic function with a rest parameter
function list<T>(...items: T[]): T[] {
  return items;
}
const helpers = { list };
console.log(helpers.list(1, 2, 3).length, helpers.list("a").join(""));
//= 3 a

//# A store's looser save<T> behind an interface
interface Store { save<T extends { id: number }>(item: T): string }
class MemoryStore {
  private count = 0;
  save<T>(item: T): string { this.count++; return `saved ${this.count}`; }
}
const store: Store = new MemoryStore();
console.log(store.save({ id: 1 }), store.save({ id: 2 }));
//= saved 1 saved 2

//# A generic method with a narrower result
interface Finder { find<T>(items: T[]): T | undefined }
class Strict {
  find<T>(items: T[]): T {
    if (items.length === 0) throw new Error("empty");
    return items[0];
  }
}
const finder: Finder = new Strict();
console.log(finder.find([4, 5]), finder.find(["a"]));
//= 4 a

//# A generic class behind an interface with map<U>
interface Mappable<T> { map<U>(change: (item: T) => U): U[] }
class Bag<T> implements Mappable<T> {
  constructor(private items: T[]) {}
  map<U>(change: (item: T) => U): U[] { return this.items.map((item) => change(item)); }
}
const bag: Mappable<number> = new Bag([1, 2]);
console.log(bag.map((n) => `n${n}`).join(" "));
//= n1 n2

//# A stored generic function that adds undefined
function padded<T>(items: T[], size: number): (T | undefined)[] {
  const result: (T | undefined)[] = [...items];
  while (result.length < size) result.push(undefined);
  return result;
}
const helpers = { padded };
console.log(helpers.padded([1], 3).length, helpers.padded(["a"], 2).map((item) => item ?? "-").join(""));
//= 3 a-

//# A local generic helper returned in an object
interface Tools { pad: <T>(items: T[]) => (T | undefined)[] }
function makeTools(size: number): Tools {
  const pad = <T>(items: T[]): (T | undefined)[] => {
    const result: (T | undefined)[] = [...items];
    while (result.length < size) result.push(undefined);
    return result;
  };
  return { pad };
}
const tools = makeTools(3);
console.log(tools.pad([1]).length, tools.pad(["a", "b"]).map((item) => item ?? "-").join(""));
//= 3 ab-

//# A local generic arrow with four type parameters
function demo(): string {
  const cross = <A, B, C, D>(left: [A, B], right: [C, D]): [A, D] => [left[0], right[1]];
  const [a, d] = cross([1, "b"], [true, "d"]);
  return `${a + 1} ${d}`;
}
console.log(demo());
//= 2 d

//# A generic function or a string
type Render = <T>(items: T[]) => string;
function show(label: Render | string): string {
  return typeof label === "string" ? label : `${label([1, 2])} ${label(["a"])}`;
}
console.log(show("none"), show((items) => `${items.length} items`));
//= none 2 items 1 items

//# A generic override that makes other containers
class Reader {
  read<T extends { id: number }, K extends keyof T>(item: T, key: K): number { return 1; }
}
class TwiceReader extends Reader {
  override read<T extends { id: number }, K extends keyof T>(item: T, key: K): number {
    const values: T[K][] = [item[key], item[key]];
    return values.length;
  }
}
const readers: Reader[] = [new Reader(), new TwiceReader()];
console.log(readers.map((reader) => reader.read({ id: 7 }, "id")).join(" "));
//= 1 2

//# A query builder's select<K>(...columns: K)
interface Query {
  select<K extends readonly string[]>(...columns: K): string;
}
const query: Query = {
  select<K extends readonly string[]>(...columns: K): string {
    return `select ${columns.length === 0 ? "*" : columns.join(", ")} from users`;
  },
};
console.log(query.select("name", "age"), "|", query.select());
//= select name, age from users | select * from users

//# A library's setting with a default, NonNullable<T>
import { Setting } from "Lib/lib.ts";
const size = new Setting<number | undefined>(undefined, 4);
console.log(size.value + 1);
//@ Lib/lib.ts
export class Setting<T> {
  readonly value: NonNullable<T>;
  constructor(given: T, fallback: NonNullable<T>) { this.value = given ?? fallback; }
}
//= 5

//# A T narrowed by "n" in x
function count<T extends object>(items: T[], keep: (item: T) => boolean): number {
  let total = 0;
  for (const item of items) {
    if ("size" in item && keep(item)) total++;
  }
  return total;
}
console.log(count([{ size: 1 }, { size: 9 }], (item) => item.size > 5), count([{ name: "a" }], () => true));
//= 1 0

//# A library's compact function, NonNullable<T>[]
import { compact } from "Lib/lib.ts";
const values: (number | undefined)[] = [1, undefined, 3];
const present: number[] = compact(values);
console.log(present.reduce((sum, value) => sum + value, 0));
//@ Lib/lib.ts
export function compact<T>(items: readonly T[]): NonNullable<T>[] {
  const result: NonNullable<T>[] = [];
  for (const item of items) if (item !== undefined && item !== null) result.push(item);
  return result;
}
//= 4

//# A callback narrower than F's constraint
function logged<F extends (value: number) => number | string>(f: F): string {
  return `result ${f(4)}`;
}
const double = (n: number): number => n * 2;
console.log(logged(double), logged((n: number): string => `n${n}`));
//= result 8 result n4

//# A value of K extends T as T
function includes<T, K extends T>(items: T[], item: K): boolean {
  const wanted: T = item;
  return items.indexOf(wanted) >= 0;
}
console.log(includes(["a", "b"], "b"), includes([1, 2], 5));
//= true false

//# A class whose method returns a narrower array
interface Table { cells(): readonly (number | string)[] }
class Sizes {
  cells(): number[] { return [1, 2]; }
}
function print<T extends Table>(table: T): string {
  return table.cells().map((cell) => `[${cell}]`).join("");
}
console.log(print(new Sizes()));
//= [1][2]

//# An argument fitting two members of a constraint
function label<T extends { id: number } | { name: string }>(item: T): string {
  return "name" in item ? "named" : "numbered";
}
console.log(label({ id: 1, name: "Ann" }), label({ id: 2 }));
//= named numbered

//# Stored validators over { length: number }
function notEmpty<T extends { readonly length: number }>(value: T): boolean {
  return value.length > 0;
}
const checks = { notEmpty };
console.log(checks.notEmpty("abc"), checks.notEmpty([1, 2]), checks.notEmpty(""));
//= true true false

//# A library's function over { length: number }
import { keep } from "Lib/lib.ts";
console.log(keep("abc"), keep([1, 2]).join(" "));
//@ Lib/lib.ts
export function keep<T extends { readonly length: number }>(item: T): T {
  return item;
}
//= abc 1 2

//# longest(a, b) over { length: number }
function longest<T extends { readonly length: number }>(a: T, b: T): T {
  return a.length >= b.length ? a : b;
}
console.log(longest("ab", "abc"), longest([1, 2], [3]).join(" "));
//= abc 1 2

//# A Box<Dog> where a Box<Animal> is expected
class Animal { constructor(readonly name: string) {} }
class Dog extends Animal {}
class Box<T> {
  constructor(readonly value: T) {}
}
function show(box: Box<Animal>): string {
  return box.value.name;
}
const box: Box<Dog> = new Box(new Dog("Rex"));
console.log(show(box));
//= Rex
