//# Calling toString() after instanceof Error on an interface
interface Outcome { readonly name: string }
function describe(outcome: Outcome): string {
  return outcome instanceof Error ? outcome.toString() : outcome.name;
}
console.log(describe({ name: "done" }), describe(new RangeError("too big")));
//= done RangeError: too big

//# Readonly array whose objects have a wider property
function labels(rows: readonly { readonly id: number | string }[]): string {
  return rows.map((row) => `#${row.id}`).join(" ");
}
const orders: { id: number }[] = [{ id: 1 }, { id: 2 }];
console.log(labels(orders));
//= #1 #2

//# Readonly array whose objects need fewer properties
interface Person { readonly name: string; readonly age?: number }
function show(people: readonly Person[]): string {
  return people.map((p) => p.age === undefined ? p.name : `${p.name} (${p.age})`).join(", ");
}
const staff: { name: string; age: number }[] = [{ name: "Ann", age: 41 }, { name: "Bo", age: 33 }];
console.log(show(staff));
//= Ann (41), Bo (33)

//# level 3 Readonly array with methods read as function properties
interface Task { run(): string }
function runAll(tasks: readonly { readonly run: () => string }[]): string {
  return tasks.map((task) => task.run()).join(" ");
}
const tasks: Task[] = [{ run() { return "build"; } }, { run() { return "test"; } }];
console.log(runAll(tasks));
//= build test

//# Readonly array whose objects have more properties
function ids(items: readonly { readonly id: number }[]): string {
  return items.map((item) => item.id).join(",");
}
const users: { id: number; name: string }[] = [{ id: 7, name: "Ann" }, { id: 9, name: "Bo" }];
console.log(ids(users));
//= 7,9

//# Readonly view of an array of object arrays
interface Cell { value: number }
function total(rows: readonly (readonly { readonly value: number }[])[]): number {
  return rows.reduce((sum, row) => sum + row.reduce((s, cell) => s + cell.value, 0), 0);
}
const grid: Cell[][] = [[{ value: 1 }, { value: 2 }], [{ value: 3 }]];
console.log(total(grid));
//= 6

//# Readonly array whose objects gain an optional property
interface Mark { x: number; label?: string }
function show(marks: readonly Mark[]): string {
  return marks.map((mark) => `${mark.x}${mark.label ?? "?"}`).join(" ");
}
const points: { x: number; label?: string }[] = [{ x: 1 }, { x: 2 }];
console.log(show(points));
//= 1? 2?

//# A library object with kind for a union
import { Signal } from "Lib/lib.ts";
type Light = { readonly kind: "on" } | { readonly kind: "off" };
function show(light: Light): string {
  return light.kind === "on" ? "shines" : "dark";
}
console.log(show(new Signal("on")), show(new Signal("off")));
//@ Lib/lib.ts
export class Signal {
  constructor(readonly kind: "on" | "off") {}
}
//= shines dark

//# A tagged union with one tag used twice
type Shape =
  | { readonly kind: "round"; readonly size: number }
  | { readonly kind: "round"; readonly size: number; readonly color?: string }
  | { readonly kind: "square"; readonly size: number };
function area(shape: Shape): number {
  return shape.kind === "round" ? 3 * shape.size ** 2 : shape.size ** 2;
}
const stored: Shape = { kind: "square", size: 4 };
console.log(area(stored));
//= 16

//# A literal with an undecided tag
type Box = { kind: "wide"; size: number } | { kind: "tall"; size: number };
function make(wide: boolean, size: number): Box {
  const kind = wide ? "wide" : "tall";
  return { kind, size };
}
const boxes = [make(true, 2), make(false, 5)];
console.log(boxes.map((box) => box.kind === "wide" ? `w${box.size}` : `t${box.size}`).join(" "));
//= w2 t5

//# level 3 A method for a readonly function property
interface Output { readonly write: (text: string) => string }
class Printer {
  constructor(private prefix: string) {}
  write(text: string): string { return this.prefix + text; }
}
function print(output: Output): string {
  const write = output.write;
  return write("ready");
}
console.log(print(new Printer("> ")));
//^ Cannot convert undefined to object

//# level 3 A closure over a generic variable set later
function once<T>(make: () => T): T {
  let result!: T;
  let done = false;
  const get = (): T => {
    if (!done) { result = make(); done = true; }
    return result;
  };
  get();
  return get();
}
let calls = 0;
console.log(once(() => ++calls), once(() => "a"), calls);
//= 1 a 1

//# level 3 A get(object, key) helper as a value
type Columns<E> = { [K in keyof E]: E[K][] };
function last<E, K extends keyof E>(columns: Columns<E>, key: K): E[K] {
  const column = columns[key];
  return column[column.length - 1];
}
const helpers = { last };
const table: Columns<{ name: string; age: number }> = { name: ["Ann", "Bo"], age: [41, 33] };
console.log(helpers.last(table, "name"), helpers.last(table, "age") + 1);
//= Bo 34

//# An override that builds arrays of E[K]
interface Events { open: string; close: number }
class Emitter<E> {
  emit<K extends keyof E>(name: K, value: E[K]): number { return 0; }
}
class Recorder<E> extends Emitter<E> {
  constructor(readonly history: { [K in keyof E]: E[K][] }) { super(); }
  override emit<K extends keyof E>(name: K, value: E[K]): number {
    const seen: E[K][] = this.history[name];
    return seen.push(value);
  }
}
const events: Emitter<Events> = new Recorder<Events>({ open: [], close: [1] });
console.log(events.emit("open", "a"), events.emit("close", 2));
//= 1 2

//# A union of arrays for a generic function
function longest<T extends readonly (string | number)[]>(items: T, limit: number): boolean {
  return items.length > limit;
}
function pick(words: boolean): number[] | string[] {
  return words ? ["a", "b"] : [1, 2, 3];
}
console.log(longest(pick(true), 2), longest(pick(false), 2));
//= false true

//# A dictionary's number key in generic code
type Lists<E> = { [K in keyof E]: E[K][] };
function first<E, K extends keyof E>(lists: Lists<E>, key: K): E[K] {
  return lists[key][0];
}
const names: Lists<Record<number, string>> = { 1: ["one"], 2: ["two", "zwei"] };
console.log(first(names, 2));
//= two

//# A union of keys for a computing function
type Columns<E> = { [K in keyof E]: E[K][] };
interface Row { name: string; age: number }
function count<E, K extends keyof E>(columns: Columns<E>, key: K): number {
  return columns[key].length;
}
const columns: Columns<Row> = { name: ["Ann", "Bo"], age: [41] };
const keys: (keyof Row)[] = ["name", "age"];
console.log(keys.map((key) => count(columns, key)).join(" "));
//= 2 1

//# Listeners counted per event through an overridden method
type Listeners<E> = { [K in keyof E]: ((value: E[K]) => void)[] };
interface Events { open: string; close: number }
class Emitter<E> {
  constructor(protected listeners: Listeners<E>) {}
  of<K extends keyof E>(name: K): Listeners<E>[K] { return this.listeners[name]; }
}
class CountingEmitter<E> extends Emitter<E> {
  reads = 0;
  override of<K extends keyof E>(name: K): Listeners<E>[K] { this.reads++; return super.of(name); }
}
const events: Emitter<Events> = new CountingEmitter<Events>({ open: [() => {}], close: [] });
const names: (keyof Events)[] = ["open", "close"];
console.log(names.map((name) => `${name} ${events.of(name).length}`).join(", "));
//= open 1, close 0

//# A stored key of an array type
class Cursor<T> {
  constructor(readonly target: T, public key: keyof T) {}
}
const cursor = new Cursor<string[]>(["a", "b"], 1);
cursor.key = 0;
console.log(cursor.target.length, cursor.key === 0);
//= 2 true

//# A mapped type with the caller's type parameter
type Rules<T, C> = { [K in keyof T]: (value: T[K], context: C) => boolean };
function check<T, C, K extends keyof T>(rules: Rules<T, C>, key: K, value: T[K], context: C): boolean {
  return rules[key](value, context);
}
function checkSize<C>(rules: Rules<{ size: number }, C>, context: C): boolean {
  return check(rules, "size", 5, context);
}
console.log(checkSize({ size: (value, limit: number) => value < limit }, 9));
//= true

//# A library's mapped type read by key
import { check, type Rules } from "Lib/lib.ts";
interface User { name: string; age: number }
const rules: Rules<User> = { name: (v) => v.length > 0, age: (v) => v >= 18 };
console.log(check(rules, "name", "Ann"), check(rules, "age", 12));
//@ Lib/lib.ts
export type Rules<E> = { [K in keyof E]: (value: E[K]) => boolean };
export function check<E, K extends keyof E>(rules: Rules<E>, key: K, value: E[K]): boolean {
  const rule = rules[key];
  return rule(value);
}
//= true false

//# A generic helper over renamed keys, stored
type Handlers<T> = { [K in keyof T as `on_${string & K}`]: T[K] };
function merge<T>(base: Handlers<T>, more: Handlers<T>): Handlers<T>[] {
  return [base, more];
}
const helpers = { merge };
const all = helpers.merge<{ open: number }>({ on_open: 3 }, { on_open: 4 });
console.log(all.map((handlers) => handlers.on_open).join(" "));
//= 3 4

//# level 3 An interface method that joins two type parameters
interface Series<T> {
  zip<U>(other: readonly U[]): [T, U][];
}
class Column<T> implements Series<T> {
  constructor(private items: T[]) {}
  zip<U>(other: readonly U[]): [T, U][] {
    return this.items.map((item, i): [T, U] => [item, other[i]!]);
  }
}
const ids: Series<number> = new Column([1, 2]);
console.log(ids.zip(["a", "b"]).map(([id, name]) => `${id}${name}`).join(" "));
//= 1a 2b

//# level 3 A library's pair-making function kept in an object
import { zip } from "Lib/lib.ts";
const tools = { zip };
console.log(tools.zip([1, 2], ["a", "b"]).map(([n, s]) => `${n}${s}`).join(" "));
//@ Lib/lib.ts
export function zip<A, B>(left: A[], right: B[]): [A, B][] {
  return left.map((item, i): [A, B] => [item, right[i]!]);
}
//= 1a 2b

//# A number[] read as readonly (number or string)[]
function join(cells: ReadonlyArray<number | string>): string {
  return cells.map((cell) => `[${cell}]`).join("");
}
const sizes: number[] = [1, 2];
const names: string[] = ["a"];
console.log(join(sizes), join(names));
//= [1][2] [a]

//# A number[] read as readonly (number or undefined)[]
function average(values: readonly (number | undefined)[]): number {
  const known = values.filter((value) => value !== undefined);
  return known.reduce((sum, value) => sum + value, 0) / known.length;
}
const measured: number[] = [2, 4, 9];
console.log(average(measured), average([1, undefined, 3]));
//= 5 2

//# A tuple read as a wider readonly tuple
type Bar = readonly [number, number | string];
function show(bar: Bar): string {
  return `${bar[0]}: ${bar[1]}`;
}
const bar: [number, number] = [3, 80];
console.log(show(bar));
//= 3: 80

//# A Dog[] read as readonly Animal[]
class Animal { constructor(readonly name: string) {} }
class Dog extends Animal { bark(): string { return `${this.name}!`; } }
function names(animals: readonly Animal[]): string {
  return animals.map((animal) => animal.name).join(" ");
}
const dogs: Dog[] = [new Dog("Rex"), new Dog("Fido")];
console.log(names(dogs), dogs[0]!.bark());
//= Rex Fido Rex!

//# A class's array read as an interface's
interface Shape { area(): number }
class Square implements Shape {
  constructor(private side: number) {}
  area(): number { return this.side ** 2; }
}
function total(shapes: readonly Shape[]): number {
  return shapes.reduce((sum, shape) => sum + shape.area(), 0);
}
const squares: Square[] = [new Square(2), new Square(3)];
console.log(total(squares));
//= 13

//# A handler that takes A & B
interface User { user: string }
interface Trace { id: number }
type Handler<C> = (context: C) => string;
function run<C, Added>(context: C & Added, handler: Handler<C & Added>): string {
  return `[${handler(context)}]`;
}
console.log(run<User, Trace>({ user: "Ann", id: 7 }, (context) => `${context.user} ${context.id}`));
//= [Ann 7]

//# Two handlers joined over A & B
interface User { user: string }
interface Trace { id: number }
type Handler<C> = (context: C) => string;
function both<A, B>(first: Handler<A>, second: Handler<B>): Handler<A & B> {
  return (context) => `${first(context)}, ${second(context)}`;
}
const handler = both((c: User) => `hello ${c.user}`, (c: Trace) => `request ${c.id}`);
console.log(handler({ user: "Ann", id: 7 }));
//= hello Ann, request 7
