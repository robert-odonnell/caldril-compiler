//# A setter that accepts more than the getter
class Box {
  private pixels = 0;
  get width(): number { return this.pixels; }
  set width(value: number | string) { this.pixels = typeof value === "string" ? parseInt(value) : value; }
}
const box = new Box();
box.width = "12px";
console.log(box.width + 1);
box.width = 5;
console.log(box.width);
//= 13
//= 5

//# An object literal's accessors with two types
let pixels = 0;
const box = {
  get width(): number { return pixels; },
  set width(value: number | string) { pixels = typeof value === "string" ? parseInt(value) : value; },
};
box.width = "12px";
console.log(box.width + 1);
//= 13

//# A getter that implements an abstract field
abstract class Shape {
  abstract readonly name: string;
  describe(): string { return `a ${this.name}`; }
}
class Polygon extends Shape {
  constructor(private corners: number) { super(); }
  get name(): string { return `${this.corners}-gon`; }
}
console.log(new Polygon(5).describe());
//= a 5-gon

//# A class that extends Map
class Counter extends Map<string, number> {
  add(key: string): this { return this.set(key, (this.get(key) ?? 0) + 1); }
}
const words = new Counter();
for (const word of ["a", "b", "a"]) words.add(word);
console.log(words.size, words.get("a"), [...words.keys()].join(" "));
//= 2 2 a b

//# A class method wider than its interface's
interface Formatter { format(value: number): string | undefined }
class Money implements Formatter {
  format(value: number | string): string { return `$${value}`; }
}
const formatter: Formatter = new Money();
console.log(formatter.format(5), new Money().format("7"));
//= $5 $7

//# A generic method overriding a plain one
class Wrapper {
  wrap(value: number): unknown { return value; }
}
class ListWrapper extends Wrapper {
  override wrap<T>(value: T): T[] { return [value]; }
}
const wrapper: Wrapper = new ListWrapper();
console.log(Array.isArray(wrapper.wrap(3)), new ListWrapper().wrap("a").length);
//= true 1

//# level 3 An override with a narrower result, generic class
class Repository<T> {
  protected items: T[] = [];
  add(item: T): void { this.items.push(item); }
  find(index: number): T | undefined { return this.items[index]; }
}
class StrictRepository<T> extends Repository<T> {
  override find(index: number): T {
    const item = this.items[index];
    if (item === undefined) throw new Error(`no item ${index}`);
    return item;
  }
}
const names = new StrictRepository<string>();
names.add("Ann");
console.log(names.find(0).toUpperCase());
//= ANN

//# An override that takes a more general callback
class Numbers {
  protected items = [1, 2, 3];
  each(visit: (item: number) => boolean): number { return this.items.filter((item) => visit(item)).length; }
}
class LooseNumbers extends Numbers {
  override each(visit: (item: number) => boolean | string): number {
    return this.items.filter((item) => visit(item) !== false).length;
  }
}
const numbers: Numbers = new LooseNumbers();
console.log(numbers.each((item) => item > 1));
//= 2

//# A readonly field that narrows the base's field
class Event {
  readonly source: string | number = "unknown";
  text(): string { return `from ${this.source}`; }
}
class PortEvent extends Event {
  override readonly source: number = 80;
  next(): number { return this.source + 1; }
}
const event = new PortEvent();
console.log(event.text(), event.next());
//= from 80 81

//# A super method used without calling it
class Table {
  cell(value: number): string { return `<${value}>`; }
}
class Report extends Table {
  override cell(value: number): string { return `[${value}]`; }
  row(values: number[]): string { return values.map(super.cell).join("") + this.cell(0); }
}
console.log(new Report().row([1, 2]));
//= <1><2>[0]

//# level 3 A static factory taken from a derived class
class Animal {
  static sound = "...";
  static cry(name: string): string { return `${name}: ${this.sound}`; }
}
class Dog extends Animal {
  static override sound = "woof";
}
const cry = Dog.cry;
console.log(cry("Rex"));
//^ Cannot convert undefined to object

//# A default static method through typeof C
class Plain {
  static format(value: number, digits: number = 1): string { return value.toFixed(digits); }
}
const kind: typeof Plain = Plain;
const format = kind.format;
console.log(format(2), format(2, 3), format === Plain.format, Plain["format"] === format);
//= 2.0 2.000 true true

//# An abstract method with overloads
abstract class Store {
  abstract read(key: string): string | undefined;
  abstract read(key: string, fallback: string): string;
  greet(): string { return `hello ${this.read("name", "nobody")}`; }
}
class MapStore extends Store {
  private values = new Map([["port", "80"]]);
  read(key: string): string | undefined;
  read(key: string, fallback: string): string;
  read(key: string, fallback?: string): string | undefined { return this.values.get(key) ?? fallback; }
}
const store: Store = new MapStore();
console.log(store.read("port"), store.greet());
//= 80 hello nobody

//# An abstract accessor field
abstract class Control {
  abstract accessor level: number;
  raise(): number { this.level += 1; return this.level; }
}
class Volume extends Control {
  accessor level = 5;
}
console.log(new Volume().raise());
//= 6

//# An accessor field in a generic class
class Cell<T> {
  accessor value: T;
  constructor(value: T) { this.value = value; }
}
const cell = new Cell("a");
cell.value += "b";
console.log(cell.value, new Cell(3).value);
//= ab 3

//# A static accessor field in a base class
class Model {
  static accessor count = 0;
  constructor() { Model.count++; }
}
class User extends Model {}
new User();
new Model();
console.log(Model.count);
//= 2

//# A library's class with a static accessor field
import { Logger } from "Lib/lib.ts";
Logger.level = 3;
console.log(Logger.level, Logger.enabled(2));
//@ Lib/lib.ts
export class Logger {
  static accessor level = 1;
  static enabled(level: number): boolean { return level <= Logger.level; }
}
//= 3 true

//# A plugin's optional hook with a type parameter
class Plugin {
  around?<T>(name: string, run: () => T): T;
}
class Trace extends Plugin {
  readonly lines: string[] = [];
  override around<T>(name: string, run: () => T): T { this.lines.push(name); return run(); }
}
function call(plugin: Plugin, name: string): number {
  return plugin.around?.(name, () => 5) ?? 0;
}
const trace = new Trace();
console.log(call(new Plugin(), "load"), call(trace, "save"), trace.lines.join(" "));
//= 0 5 save

//# A handler class with members such as "user:created"
class Handlers {
  "user:created"(name: string): string { return `welcome ${name}`; }
  "user:deleted"(name: string): string { return `goodbye ${name}`; }
}
const handlers = new Handlers();
console.log(handlers["user:created"]("Ann"), handlers["user:deleted"]("Bo"));
//= welcome Ann goodbye Bo

//# A library's class with negative number names
import { Steps } from "Lib/lib.ts";
const steps = new Steps();
console.log(steps[-1], steps[1]);
//@ Lib/lib.ts
export class Steps {
  [-1] = "back";
  [1] = "forward";
}
//= back forward

//# A generic class over a class over Base<string>
class Store<T> {
  protected items: T[] = [];
  add(item: T): number { return this.items.push(item); }
}
class TextStore extends Store<string> {
  text(): string { return this.items.join(" "); }
}
class TaggedStore<Tag> extends TextStore {
  constructor(readonly tag: Tag) { super(); }
}
const store = new TaggedStore(7);
store.add("a");
store.add("b");
console.log(store.tag, store.text());
//= 7 a b

//# level 3 Calling an optional static function field
class Hooks { static done?: () => number; }
console.log(Hooks.done?.());
Hooks.done = () => 4;
console.log(Hooks.done?.());
//= undefined
//= 4
