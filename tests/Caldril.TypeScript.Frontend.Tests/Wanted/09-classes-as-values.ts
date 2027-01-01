//# A generic class passed as a value
class Box<T> {
  constructor(readonly value: T) {}
}
function build<T>(kind: new (value: number) => T): T {
  return new kind(5);
}
const Kind = Box;
console.log(build(Box).value, new Kind("a").value);
//= 5 a

//# A constructor that takes the class itself
class Node {
  constructor(readonly depth: number, readonly kind?: typeof Node) {}
  child(): Node { return this.kind === undefined ? this : new this.kind(this.depth + 1); }
}
console.log(new Node(1, Node).child().depth, new Node(4).child().depth);
//= 2 4

//# A library tests instanceof with a passed class
import { throws } from "Lib/lib.ts";
console.log(throws(() => { throw new RangeError("far"); }, RangeError));
console.log(throws(() => { throw new TypeError("odd"); }, RangeError));
//@ Lib/lib.ts
export function throws(run: () => void, kind: new (message?: string) => Error): boolean {
  try { run(); } catch (error) { return error instanceof kind; }
  return false;
}
//= true
//= false

//# A class with overloaded constructors in a variable
class Point {
  readonly text: string;
  constructor(x: number, y: number);
  constructor(text: string);
  constructor(first: number | string, y?: number) { this.text = y === undefined ? `${first}` : `${first},${y}`; }
}
let kind = Point;
console.log(new kind(1, 2).text, new kind("3,4").text);
//= 1,2 3,4

//# A create(kind, ...args) factory, overloaded constructor
class Path {
  readonly text: string;
  constructor(text: string);
  constructor(first: string, ...more: string[]);
  constructor(first: string, ...more: string[]) { this.text = [first, ...more].join("/"); }
}
function make<T>(kind: new (...parts: [string, ...string[]]) => T, ...parts: [string, ...string[]]): T {
  return new kind(...parts);
}
console.log(make(Path, "usr", "bin").text);
//= usr/bin

//# A library's class with overloaded constructors as value
import { Point } from "Lib/lib.ts";
function all<T>(kind: new (text: string) => T, texts: string[]): T[] {
  return texts.map((text) => new kind(text));
}
console.log(all(Point, ["1,2", "3,4"]).map((point) => point.text).join(" "));
//@ Lib/lib.ts
export class Point {
  readonly text: string;
  constructor(x: number, y: number);
  constructor(text: string);
  constructor(first: number | string, y?: number) { this.text = y === undefined ? `${first}` : `${first},${y}`; }
}
//= 1,2 3,4

//# An abstract class inside a function
function demo(): string {
  abstract class Rule {
    abstract test(n: number): boolean;
    label(n: number): string { return this.test(n) ? "ok" : "bad"; }
  }
  class Even extends Rule { test(n: number): boolean { return n % 2 === 0; } }
  const rule = new Even();
  return `${rule.label(2)} ${rule.label(3)}`;
}
console.log(demo());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A generic class inside a function
function demo(): string {
  class Pair<A, B> {
    constructor(readonly first: A, readonly second: B) {}
    swap(): Pair<B, A> { return new Pair(this.second, this.first); }
  }
  const pair = new Pair(1, "a").swap();
  return `${pair.first}${pair.second}`;
}
console.log(demo());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A class inside a generic function
interface Queue<T> { push(item: T): void; next(): T | undefined }
function makeQueue<T>(start: T[]): Queue<T> {
  class ArrayQueue implements Queue<T> {
    private items: T[] = [...start];
    push(item: T): void { this.items.push(item); }
    next(): T | undefined { return this.items.shift(); }
  }
  return new ArrayQueue();
}
const queue = makeQueue(["a"]);
queue.push("b");
console.log(queue.next(), queue.next());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class with default and rest parameters
function demo(): string {
  class Line {
    readonly parts: string[];
    constructor(readonly separator: string = "-", ...parts: string[]) { this.parts = parts; }
    text(): string { return this.parts.join(this.separator); }
  }
  return `${new Line("+", "a", "b").text()} ${new Line().parts.length}`;
}
console.log(demo());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class that uses a later variable
function demo(): string {
  class Greeter {
    greet(name: string): string { return `${greeting} ${name}`; }
  }
  const greeting = "hello";
  return new Greeter().greet("Ann");
}
console.log(demo());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class that extends Base<number>
class Source<T> {
  constructor(protected items: T[]) {}
  first(): T | undefined { return this.items.at(0); }
}
function demo(offset: number): number {
  class Shifted extends Source<number> {
    override first(): number { return (super.first() ?? 0) + offset; }
  }
  return new Shifted([4, 5]).first();
}
console.log(demo(10));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class whose base has a base
interface Named { name(): string }
class Entity { id = 1; }
class Animal extends Entity implements Named { name(): string { return "animal"; } }
function demo(name: string): string {
  class Pet extends Animal {
    override name(): string { return `${name}#${this.id}`; }
  }
  return new Pet().name();
}
console.log(demo("Rex"));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class whose base has static members
class Task {
  static count = 0;
  constructor() { Task.count++; }
  run(): string { return "nothing"; }
}
function demo(text: string): string {
  class Say extends Task {
    override run(): string { return text; }
  }
  return `${new Say().run()} ${Task.count}`;
}
console.log(demo("hi"), demo("ho"));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class over one with static block
class Codes {
  static names = new Map<number, string>();
  static { Codes.names.set(404, "missing"); }
  name(code: number): string { return Codes.names.get(code) ?? "?"; }
}
function demo(prefix: string): string {
  class Prefixed extends Codes {
    override name(code: number): string { return prefix + super.name(code); }
  }
  return new Prefixed().name(404);
}
console.log(demo("is "));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class that extends an alias
class Animal { name(): string { return "animal"; } }
const Base = Animal;
function demo(suffix: string): string {
  class Pet extends Base {
    override name(): string { return super.name() + suffix; }
  }
  return new Pet().name();
}
console.log(demo("!"));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class with any static initializer
function demo(first: string): string {
  class Registry {
    static names: string[] = [first];
    static add(name: string): number { return Registry.names.push(name); }
  }
  Registry.names.push("b");
  return Registry.names.join(" ");
}
console.log(demo("a"), demo("c"));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class with a quoted static name
function demo(): string {
  class Headers {
    static "content-type" = "text";
  }
  return Headers["content-type"];
}
console.log(demo());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A class that extends a returned class
class Animal { constructor(readonly name: string) {} }
function walking(steps: number) {
  return class extends Animal { walk(): string { return `${this.name} walks ${steps}`; } };
}
const Walker = walking(4);
class Dog extends Walker {
  bark(): string { return `${this.name} barks`; }
}
const dog = new Dog("Rex");
console.log(dog.walk(), dog.bark());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# A local class with static methods and accessors
function demo(unit: string): string {
  class Length {
    private constructor(private value: number) {}
    static of(value: number): Length { return new Length(value); }
    static get unit(): string { return unit; }
    text(): string { return `${this.value}${Length.unit}`; }
  }
  return Length.of(3).text();
}
console.log(demo("cm"), demo("in"));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class with a static block
function demo(count: number): number {
  class Table {
    static total = 0;
    static { for (let i = 1; i <= count; i++) Table.total += i; }
  }
  return Table.total;
}
console.log(demo(3), demo(4));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class reads another object's #private
function demo(): string {
  class Id {
    #value: number;
    constructor(value: number) { this.#value = value; }
    equals(other: Id): boolean { return this.#value === other.#value; }
  }
  return `${new Id(1).equals(new Id(1))} ${new Id(1).equals(new Id(2))}`;
}
console.log(demo());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A local class uses #private in a callback
function demo(): string {
  class Scale {
    #factor: number;
    constructor(factor: number) { this.#factor = factor; }
    apply(values: number[]): number[] { return values.map((value) => value * this.#factor); }
  }
  return new Scale(3).apply([1, 2]).join(" ");
}
console.log(demo());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A class declared directly in a switch case
function name(kind: number): string {
  switch (kind) {
    case 1:
      class One { text(): string { return "one"; } }
      return new One().text();
    default:
      return "other";
  }
}
console.log(name(1), name(2));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
