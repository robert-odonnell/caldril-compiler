//# An imported overloaded function used as a value
import { label } from "Lib/lib.ts";
const show: (n: number) => string = label;
const names: string[] = [];
for (const n of [1, 2]) names.push(show(n));
console.log(names.join(" "));
//@ Lib/lib.ts
export function label(value: number): string;
export function label(value: boolean): string;
export function label(value: number | boolean): string {
  return typeof value === "number" ? `#${value}` : value ? "yes" : "no";
}
//= #1 #2

//# An imported function with a default as callback
import { pad } from "Lib/lib.ts";
function row(cells: string[], format: (cell: string) => string): string {
  return cells.map((cell) => format(cell)).join("|");
}
console.log(row(["a", "bcd"], pad));
//@ Lib/lib.ts
export function pad(text: string, width: number = 4): string {
  return text.padEnd(width, ".");
}
//= a...|bcd.

//# Optional parameters where the type has a rest
type Listener = (event: string, ...values: number[]) => string;
const listeners: Listener[] = [];
listeners.push((event, count = 1) => `${event} x${count}`);
listeners.push((event, x = 0, y = 0) => `${event} at ${x},${y}`);
console.log(listeners.map((listener) => listener("click", 4)).join("; "));
//= click x4; click at 4,0

//# A recursive function expression with a default parameter
const halvings: (n: number) => number = function count(n, steps = 0): number {
  return n < 2 ? steps : count(n / 2, steps + 1);
};
console.log(halvings(8), halvings(100));
//= 3 6

//# An imported overloaded function kept in a constant
import { label } from "Lib/lib.ts";
const show = label;
console.log(show(3), show(true), show === label);
//@ Lib/lib.ts
export function label(value: number): string;
export function label(value: boolean): string;
export function label(value: number | boolean): string {
  return typeof value === "number" ? `#${value}` : value ? "yes" : "no";
}
//= #3 yes true

//# level 3 An overloaded static method with type parameters
class Lists {
  static filled<T>(value: T): T[];
  static filled<T>(value: T, count: number): T[];
  static filled<T>(value: T, count: number = 1): T[] {
    const items: T[] = [];
    for (let i = 0; i < count; i++) items.push(value);
    return items;
  }
}
console.log(Lists.filled("a").length, Lists.filled(7, 3).join(" "));
//= 1 7 7 7

//# An overloaded static method that is a generator
class Numbers {
  static range(end: number): Generator<number>;
  static range(start: number, end: number): Generator<number>;
  static *range(first: number, second?: number): Generator<number> {
    const end = second ?? first;
    for (let n = second === undefined ? 0 : first; n < end; n++) yield n;
  }
}
console.log([...Numbers.range(3)].join(" "), [...Numbers.range(5, 7)].join(" "));
//= 0 1 2 5 6

//# level 3 A local overloaded function with five type parameters
function demo(): string {
  function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C;
  function pipe<A, B, C, D, E>(a: A, f: (a: A) => B, g: (b: B) => C, h: (c: C) => D, i: (d: D) => E): E;
  function pipe<A, B, C, D, E>(a: A, f: (a: A) => B, g: (b: B) => C, h?: (c: C) => D, i?: (d: D) => E): C | E {
    const c = g(f(a));
    return h !== undefined && i !== undefined ? i(h(c)) : c;
  }
  return pipe(2, (n) => n + 1, (n) => `n${n}`, (s) => s.length, (n) => n > 1 ? "long" : "short");
}
console.log(demo());
//= long

//# level 3 Overriding a generic method that has overloads
class Settings {
  protected values = new Map<string, string>([["host", "local"]]);
  get(key: string): string | undefined;
  get<F>(key: string, fallback: F): string | F;
  get<F>(key: string, fallback?: F): string | F | undefined { return this.values.get(key) ?? fallback; }
}
class LoudSettings extends Settings {
  override get(key: string): string | undefined;
  override get<F>(key: string, fallback: F): string | F;
  override get<F>(key: string, fallback?: F): string | F | undefined { return this.values.get(key)?.toUpperCase() ?? fallback; }
}
const settings: Settings = new LoudSettings();
console.log(settings.get("host"), settings.get("port", 80));
//= LOCAL 80

//# get(key, fallback) on one of two stores
class Memory {
  get(key: string): string | undefined;
  get<F>(key: string, fallback: F): string | F;
  get<F>(key: string, fallback?: F): string | F | undefined { return key === "a" ? "memory" : fallback; }
}
class Disk {
  get(key: string): string | undefined;
  get<F>(key: string, fallback: F): string | F;
  get<F>(key: string, fallback?: F): string | F | undefined { return key === "b" ? "disk" : fallback; }
}
function read(cache: Memory | Disk): string { return `${cache.get("a", 0)}`; }
console.log(read(new Memory()), read(new Disk()));
//= memory 0

//# An overloaded generic method behind an interface
interface Source {
  get(key: string): string | undefined;
  get<F>(key: string, fallback: F): string | F;
}
class Environment {
  get(key: string): string | undefined;
  get<F>(key: string, fallback: F): string | F;
  get<F>(key: string, fallback?: F): string | F | undefined { return key === "home" ? "/root" : fallback; }
}
const source: Source = new Environment();
console.log(source.get("home"), source.get("port", 80));
//= /root 80

//# level 3 An overloaded method with a rest, without type
class Log {
  private lines: string[] = [];
  add(line: string): void;
  add(first: string, ...more: string[]): void;
  add(first: string, ...more: string[]): void { this.lines.push([first, ...more].join(" ")); }
  text(): string { return this.lines.join("; "); }
}
const log = new Log();
const add = log.add;
add("start");
add("loaded", "3", "files");
console.log(log.text());
//^ Cannot convert undefined to object

//# level 3 A function that always throws, as a callback
function fail(): never {
  throw new Error("no value");
}
function valueOr(value: number | undefined, otherwise: () => number): number {
  return value ?? otherwise();
}
console.log(valueOr(3, fail));
try { valueOr(undefined, fail); } catch (e) { console.log((e as Error).message); }
//= 3
//= no value

//# A function of a wider parameter as callback
function show(value: number | string): string {
  return `<${value}>`;
}
function list(items: number[], format: (item: number) => string): string {
  return items.map((item) => format(item)).join("");
}
console.log(list([1, 2], show));
//= <1><2>

//# A function of a narrower result as callback
function size(): number {
  return 42;
}
function cell(name: string, read: () => number | string): string {
  return `${name}=${read()}`;
}
console.log(cell("size", size));
//= size=42

//# A class factory where an interface is expected
interface Reader { read(): string }
class TextFile {
  constructor(private text: string) {}
  read(): string { return this.text; }
}
function makeFile(): TextFile { return new TextFile("hello"); }
function open(make: () => Reader): string { return make().read(); }
console.log(open(makeFile));
//= hello

//# A subclass factory where the base is expected
class Bag<T> {
  protected items: T[] = [];
  add(item: T): this { this.items.push(item); return this; }
  get size(): number { return this.items.length; }
}
class Stack<T> extends Bag<T> {
  peek(): T | undefined { return this.items.at(-1); }
}
function makeStack(): Stack<number> { return new Stack<number>().add(1).add(2); }
function count(make: () => Bag<number>): number { return make().size; }
console.log(count(makeStack));
//= 2

//# An async function where a wider result fits
async function loadCount(): Promise<number> {
  return 5;
}
async function show(load: () => Promise<number | undefined>): Promise<string> {
  const value = await load();
  return value === undefined ? "none" : `${value} items`;
}
console.log(await show(loadCount));
//= 5 items

//# Several call signatures, one with a rest
interface Join {
  (one: string): string;
  (first: string, ...more: string[]): string;
}
const path: Join = (first: string, ...more: string[]): string => [first, ...more].join("/");
console.log(path("usr"), path("usr", "local", "bin"));
//= usr usr/local/bin
