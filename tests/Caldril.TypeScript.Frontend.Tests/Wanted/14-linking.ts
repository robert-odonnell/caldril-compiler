//# A library's file as an object
import * as units from "Lib/lib.ts";
function describe(table: { readonly metre: number; readonly foot: number }): string {
  return `${table.foot / table.metre}`;
}
const table = units;
console.log(describe(units), table === units);
//@ Lib/lib.ts
export const metre = 1;
export const foot = 0.25;
//= 0.25 true

//# Overriding a library's method with a looser parameter
import { Handler, type Message } from "Lib/lib.ts";
class Quiet extends Handler {
  override handle(message: { readonly text: string }): string { return `(${message.text})`; }
}
const handlers: Handler[] = [new Handler(), new Quiet()];
const message: Message = { id: 7, text: "hello" };
console.log(handlers.map((handler) => handler.handle(message)).join(" "));
//@ Lib/lib.ts
export interface Message { readonly id: number; readonly text: string }
export class Handler {
  handle(message: Message): string { return `${message.id}:${message.text}`; }
}
//= 7:hello (hello)

//# level 3 new on a library's class with overloaded constructors
import { Point } from "Lib/lib.ts";
const a = new Point(1, 2);
const b = new Point("3,4");
console.log(a.x + b.x, a.y + b.y);
//@ Lib/lib.ts
export class Point {
  readonly x: number;
  readonly y: number;
  constructor(x: number, y: number);
  constructor(text: string);
  constructor(first: number | string, y: number = 0) {
    const parts = typeof first === "string" ? first.split(",").map((part) => parseInt(part)) : [first, y];
    this.x = parts[0];
    this.y = parts[1];
  }
}
//= 4 6

//# Passing a library's class with overloaded constructors
import { Label } from "Lib/lib.ts";
function make<T>(kind: new (text: string) => T): T {
  return new kind("door");
}
console.log(make(Label).text);
//@ Lib/lib.ts
export class Label {
  readonly text: string;
  constructor(text: string);
  constructor(id: number, prefix: string);
  constructor(first: string | number, prefix: string = "") { this.text = `${prefix}${first}`; }
}
//= door

//# A static member read through a variable class
import { Circle, Square } from "Lib/lib.ts";
function sides(kind: typeof Circle | typeof Square): number {
  return kind.sides;
}
let kind: typeof Square = Square;
console.log(sides(Circle), sides(Square), kind.sides);
//@ Lib/lib.ts
export class Circle { static sides = 0; }
export class Square { static sides = 4; }
//= 0 4 4

//# A library's error where an interface is expected
import { HttpError } from "Lib/lib.ts";
interface Problem { readonly message: string; readonly status: number }
function log(problem: Problem): string {
  return `${problem.status} ${problem.message}`;
}
console.log(log(new HttpError(404, "not found")));
//@ Lib/lib.ts
export class HttpError extends Error {
  constructor(readonly status: number, message: string) { super(message); }
}
//= 404 not found

//# A library's static accessor that uses this
import { Model } from "Lib/lib.ts";
class User extends Model { static override table = "users"; }
console.log(User.source, "|", Model.source);
//@ Lib/lib.ts
export class Model {
  static table = "none";
  static get source(): string { return `from ${this.table}`; }
}
//= from users | from none

//# A library's static create() read as a value
import { Model } from "Lib/lib.ts";
class User extends Model { override name(): string { return "user"; } }
const create = User.create;
console.log(create().name(), Model.create().name());
//@ Lib/lib.ts
export class Model {
  name(): string { return "model"; }
  static create(): Model { return new this(); }
}
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# A library's instance where an interface is expected
import { MemoryFile } from "Lib/lib.ts";
interface Reader { read(): string }
function first(reader: Reader): string {
  return reader.read().split(" ")[0];
}
console.log(first(new MemoryFile("hello world")));
//@ Lib/lib.ts
export class MemoryFile {
  constructor(private text: string) {}
  read(): string { return this.text; }
}
//= hello

//# A library's generator function with type parameters
import { chunks } from "Lib/lib.ts";
const parts: string[] = [];
for (const chunk of chunks([1, 2, 3], 2)) parts.push(chunk.join("+"));
console.log(parts.join(" "), [...chunks(["a"], 2)].length);
//@ Lib/lib.ts
export function* chunks<T>(items: readonly T[], size: number): Generator<T[]> {
  for (let i = 0; i < items.length; i += size) yield items.slice(i, i + size);
}
//= 1+2 3 1

//# Overriding a library's generic method
import { Store } from "Lib/lib.ts";
class LoudStore extends Store {
  override put<T>(key: string, value: T): T { this.log.push(`put ${key}`); return super.put(key, value); }
  log: string[] = [];
}
const store = new LoudStore();
console.log(store.put("a", 5) + 1, store.log.join(" "), store.count);
//@ Lib/lib.ts
export class Store {
  count = 0;
  put<T>(key: string, value: T): T { this.count++; return value; }
}
//= 6 put a 1

//# level 3 An inherited library generic method behind an interface
import { Reader } from "Lib/lib.ts";
interface Source { pick<T>(items: T[], index: number): T }
class Offset extends Reader { name = "offset"; }
function use(source: Source): string {
  return `${source.pick([1, 2], 1)}${source.pick(["a"], 0)}`;
}
console.log(use(new Offset()));
//@ Lib/lib.ts
export class Reader {
  pick<T>(items: T[], index: number): T { return items[index]; }
}
//= 2a

//# An exported overridden method with five type parameters
import { Joiner, LoudJoiner } from "Lib/lib.ts";
const joiners: Joiner<string>[] = [new Joiner("-"), new LoudJoiner("+")];
console.log(joiners.map((joiner) => joiner.join(1, "a", true, 2, "b")).join(" "));
//@ Lib/lib.ts
export class Joiner<S> {
  constructor(readonly separator: S) {}
  join<A, B, C, D, E>(a: A, b: B, c: C, d: D, e: E): number { return [a, b, c, d, e].length; }
}
export class LoudJoiner<S> extends Joiner<S> {
  override join<A, B, C, D, E>(a: A, b: B, c: C, d: D, e: E): number { return super.join(a, b, c, d, e) * 10; }
}
//= 5 50

//# An exported override with an inline object type
import { Table, NumberTable } from "Lib/lib.ts";
const table: Table<number> = new NumberTable();
console.log(table.put({ key: 4 }, "x"), new Table<string>().put({ key: "k" }, 1));
//@ Lib/lib.ts
export class Table<K> {
  put<V>(entry: { key: K }, value: V): string { return "base"; }
}
export class NumberTable extends Table<number> {
  override put<V>(entry: { key: number }, value: V): string { return `number ${entry.key + 1}`; }
}
//= number 5 base

//# An override with a library's inline object type
import { origin } from "Lib/lib.ts";
class Table<K> {
  put<V>(entry: { key: K }, value: V): string { return "base"; }
}
class NumberTable extends Table<number> {
  override put<V>(entry: { key: number }, value: V): string { return `number ${entry.key + 1}`; }
}
const table: Table<number> = new NumberTable();
console.log(table.put(origin(), "x"));
//@ Lib/lib.ts
export function origin(): { key: number } { return { key: 4 }; }
//= number 5

//# level 3 A library's static method with defaults as value
import { Money } from "Lib/lib.ts";
function row(values: number[], show: (value: number) => string): string {
  return values.map((value) => show(value)).join(" ");
}
console.log(row([1, 2], Money.format));
//@ Lib/lib.ts
export class Money {
  static format(value: number, currency: string = "$"): string { return `${currency}${value}`; }
}
//= $1 $2

//# A library's generic class behind an own interface
import { Bag } from "Lib/lib.ts";
interface Mappable<T> { map<U>(change: (item: T) => U): U[] }
function names(items: Mappable<number>): string {
  return items.map((n) => `n${n}`).join(" ");
}
console.log(names(new Bag([1, 2])));
//@ Lib/lib.ts
export class Bag<T> {
  constructor(private items: T[]) {}
  map<U>(change: (item: T) => U): U[] { return this.items.map((item) => change(item)); }
}
//= n1 n2

//# A library function views T as readonly array
import { widest } from "Lib/lib.ts";
const sizes: number[] = [4, 9, 2];
console.log(widest(sizes), widest(["a", "bcd"]));
//@ Lib/lib.ts
function texts(items: readonly (string | number)[]): string[] { return items.map((item) => `${item}`); }
export function widest<T extends readonly (string | number)[]>(items: T): number {
  const all: readonly (string | number)[] = items;
  return texts(all).reduce((width, text) => Math.max(width, text.length), 0);
}
//= 1 3

//# A library function that collects elements of T
import { withoutFirst } from "Lib/lib.ts";
const sizes: number[] = [4, 9, 2];
console.log(withoutFirst(sizes).map((size) => size + 1).join(" "), withoutFirst(["a", "b"]).join(""));
//@ Lib/lib.ts
export function withoutFirst<T extends readonly (string | number)[]>(items: T): T[number][] {
  const result: T[number][] = [];
  let first = true;
  for (const item of items) {
    if (!first) result.push(item);
    first = false;
  }
  return result;
}
//= 10 3 b

//# level 3 A library's overloaded function over T extends array
import { at } from "Lib/lib.ts";
const sizes: number[] = [4, 9];
console.log(at(sizes) + 1, at(sizes, 1) + 1);
//@ Lib/lib.ts
export function at<T extends readonly (string | number)[]>(items: T): T[number];
export function at<T extends readonly (string | number)[]>(items: T, index: number): T[number];
export function at<T extends readonly (string | number)[]>(items: T, index: number = 0): T[number] {
  return items[index];
}
//= 5 10

//# level 3 A library's generic arrow over T extends array
import { first } from "Lib/lib.ts";
const sizes: number[] = [4, 9];
console.log(first(sizes) + 1, first(["a"]).length);
//@ Lib/lib.ts
export const first = <T extends readonly (string | number)[]>(items: T): T[number] => items[0];
//= 5 1

//# number[] or string[] for a library's T
import { size } from "Lib/lib.ts";
function pick(words: boolean): number[] | string[] {
  return words ? ["a", "b"] : [1, 2, 3];
}
console.log(size(pick(true)), size(pick(false)));
//@ Lib/lib.ts
export function size<T extends readonly (string | number)[]>(items: T): number {
  let total = 0;
  for (const item of items) total += `${item}`.length;
  return total;
}
//= 2 3
