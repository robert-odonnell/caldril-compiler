//# static super resolves the inherited constructor method
class Failure extends Error { static twice(): string { return typeof super.toString; } }
console.log(Failure.twice());
//= function

//# generic statics, a generic class has one set of static members
class Box<T> {
  static made = 0;
  static readonly LABEL = "box";
  private static registry: string[] = [];
  constructor(readonly value: T) {
    Box.made++;
  }
  static of<U>(value: U): Box<U> {
    Box.registry.push(`of ${Box.made}`);
    return new this<U>(value);
  }
  static describe(): string {
    return `${Box.LABEL}: ${Box.made} made, ${Box.registry.length} registered`;
  }
  static get count(): number {
    return Box.made;
  }
  get(): T {
    return this.value;
  }
}
const a = Box.of(1);
const b = Box.of("two");
const c = new Box<boolean>(true);
console.log(`${a.get() + 1} ${b.get().length} ${c.get()}`);
console.log(Box.describe());
console.log(`${Box.count} ${Box.made}`);
//= 2 3 true
//= box: 3 made, 2 registered
//= 3 3

//# generic statics, static generic methods build instances of their own type arguments
class Pipeline<In, Out> {
  private constructor(
    private readonly run: (input: In) => Out,
    readonly names: string[],
  ) {}
  static start<T>(): Pipeline<T, T> {
    return new Pipeline<T, T>((input: T) => input, []);
  }
  then<Next>(name: string, stage: (input: Out) => Next): Pipeline<In, Next> {
    const previous = this.run;
    return new Pipeline<In, Next>((input: In) => stage(previous(input)), [...this.names, name]);
  }
  execute(input: In): Out {
    return this.run(input);
  }
}
class ListNode<T> {
  next: ListNode<T> | null = null;
  constructor(readonly value: T) {}
}
class LinkedList<T> {
  private head: ListNode<T> | null = null;
  private count = 0;
  static from<T>(items: T[]): LinkedList<T> {
    const list = new LinkedList<T>();
    for (let i = items.length - 1; i >= 0; i--) list.push(items[i]);
    return list;
  }
  push(value: T): void {
    const node = new ListNode(value);
    node.next = this.head;
    this.head = node;
    this.count++;
  }
  first(): T | null {
    return this.head === null ? null : this.head.value;
  }
  get size(): number {
    return this.count;
  }
}
const p = Pipeline.start<number>().then("double", (x) => x * 2).then("show", (x) => `#${x}`);
console.log(`${p.execute(21)} ${p.names.join(">")}`);
const list = LinkedList.from(["a", "b", "c"]);
console.log(`${list.size} ${list.first() ?? "null"}`);
const numbers = LinkedList.from<number>([7]);
console.log(`${numbers.size} ${numbers.first() ?? "null"}`);
//= #42 double>show
//= 3 a
//= 1 7

//# level 3 generic statics, static methods with type parameters and static blocks
class Util {
  static first<T>(xs: T[]): T {
    return xs[0];
  }
  static count<T>(xs: T[], keep: (x: T) => boolean): number {
    let n = 0;
    for (const x of xs) if (keep(x)) n++;
    return n;
  }
}
const log: string[] = [];
class Registry<K> {
  static entries = 0;
  static {
    Registry.entries = 10;
    log.push("registry ready");
  }
  constructor(readonly key: K) {
    Registry.entries++;
  }
}
log.push(`before ${Registry.entries}`);
new Registry<string>("a");
new Registry<number>(1);
console.log(`${Util.first(["x", "y"])} ${Util.first([3, 4])} ${Util.count([1, 2, 3, 4], (x) => x % 2 === 0)}`);
console.log(`${log.join(", ")} ${Registry.entries}`);
//= x 3 2
//= registry ready, before 10 12

//# A static method, getter or setter belongs to its class and is called through it
class C {
  private static held = 1;
  static make(): number { return 7; }
  static get value(): number { return C.held; }
  static set value(v: number) { C.held = v; }
}
console.log(C.make()); console.log(C.value); C.value = 5; console.log(C.value);
//= 7
//= 1
//= 5

//# or through a class derived from it
class C { static make(): number { return 7; } static get three(): number { return 3; } }
class D extends C {}
console.log(D.make()); console.log(D.three);
//= 7
//= 3

//# called through it
class C { static make(): number { return 7; } }
console.log(new C().make());
//! TS2576

//# alone one per isolate
import { State, child } from "./state.ts";
State.n = 5;
console.log(runIsolated(() => child()));
console.log(`here ${State.n}`);
//@ state.ts
export class State { static n = 1; }
export function child(): string { return `in the child ${State.n}`; }
//= in the child 1
//= here 5

//# `static readonly ORIGIN = new Point(0, 0)` is one object per isolate
class Point { static readonly ORIGIN = new Point(0, 0); constructor(public x: number, public y: number) {} }
const a = Point.ORIGIN; const b = Point.ORIGIN;
a.x = 4;
console.log(a === b); console.log(Point.ORIGIN.x);
//= true
//= 4

//# each static field's initializer and each static block's statements, in source order
function say(s: string): string { console.log(s); return s; }
say("before");
class C {
  static a = say("a");
  static { say("block 1"); }
  static b = say("b");
  static { say("block 2"); }
}
say("after");
//= before
//= a
//= block 1
//= b
//= block 2
//= after

//# A static block's statements are ordinary statements
class C {
  static sum = 0;
  static {
    for (const n of [1, 2, 3]) { C.sum += n; }
    try { throw new Error("caught"); } catch (e) { if (e instanceof Error) { console.log(C.sum); console.log(e.message); } }
  }
}
//= 6
//= caught

//# alone an error none of them catches ends the run
class C { static { if (C.fails()) { throw new Error("bad block"); } } static fails(): boolean { return true; } }
console.log("never");
//^ trap Caldril.TypeScript.Runtime.Error: bad block

//# a class field can infer its type from constructor initialization
class Gear { size; constructor() { this.size = 1; } }
console.log(new Gear().size);
//= 1

//# level 4 a later assignment does not establish static initialization
class Slot { static value: number; }
Slot.value = 7;
console.log(Slot.value);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# level 4 a static readonly field must be initialized before it is read
class S { static readonly V: number; }
console.log(S.V);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# static state, a static field without an initializer needs a type with undefined
class Slot { static value: number | undefined; }
console.log(Slot.value);
Slot.value = 7;
console.log(Slot.value);
//= undefined
//= 7

//# A static field whose type holds the absent value (`static note?: string`) holds it until assigned
class C { static note?: string; }
console.log(C.note); C.note = "set"; console.log(C.note);
//= undefined
//= set

//# level 4 an uninitialized static field cannot be read
class C { static n: number; }
console.log(C.n);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# a type that includes `undefined`
class C { static n: number | undefined; }
console.log(C.n);
//= undefined

//# alone Traps `NullDeref`, "'C.x' is read before its declaration has run
function early(): string { return C.x; }
console.log(early());
class C { static x = ["a"].join(""); }
//^ trap NullDeref: main.ts:1:35: FirstValue of class C

//# it reads the field's current value, live
import { C, bump } from "./c.ts";
console.log(C.n); bump(); console.log(C.n);
//@ c.ts
export class C { static n = 0; }
export function bump(): void { C.n++; }
//= 0
//= 1

//# level 4 inherited construction cannot omit a required argument
class A { static make(): A { return new this(); } }
class B extends A { constructor(n: number) { super(); console.log(n); } }
B.make();
//! inherited-static-constructor

//# from any file, through the class that declares the field: `C.x = v`
import { C } from "./c.ts";
C.x = 3;
console.log(C.x);
//@ c.ts
export class C { static x = 1; }
//= 3

//# (`readonly`, `private` and `protected` decide)
class C { private static x = 1; }
C.x = 2;
//! TS2341

//# a write through a derived constructor creates an own field
class C { static x = 1; }
class D extends C {}
D.x = 2;
console.log(C.x, D.x);
//= 1 2

//# a read through `D` reads `C.x`
class C { static x = 1; }
class D extends C {}
console.log(D.x); C.x = 5; console.log(D.x);
//= 1
//= 5

//# level 4 inherited construction cannot expose a private constructor
class Base {
  static make(): Base { return new this(); }
  static factory(): new () => Base { return this; }
}
class Derived extends Base {
  private constructor() { super(); }
  static own(): Derived { return new this(); }
}
console.log(Derived.own() instanceof Derived);
Derived.make();
new (Derived.factory())();
//! inherited-static-constructor
//! inherited-static-constructor

//# static state, an inherited static cannot use an inaccessible constructor
class Base {
  static make(): Base { return new this(); }
  static factory(): new () => Base { return this; }
}
class Derived extends Base {
  private constructor() { super(); }
  static own(): Derived { return new this(); }
}
console.log(Derived.own() instanceof Derived);
//= true

//# In a static member, field initializer or block, including through arrows, they are typed from the declaring class
class C {
  static a = 1;
  static b = this.a + 1;
  static c = (() => this.b + 1)();
  static { const f = () => this.c + 1; console.log(this.a); console.log(this.b); console.log(this.c); console.log(f()); }
}
//= 1
//= 2
//= 3
//= 4

//# and its base
class B { static f(): number { return 1; } }
class C extends B {
  static a = super.f();
  static { console.log(super.f()); }
  static g(): number { const h = () => super.f(); return h(); }
}
console.log(C.a); console.log(C.g());
//= 1
//= 1
//= 1

//# level 4 a derived constructor must accept the declaring signature
class C { constructor(readonly n: number) {} static create(): C { return new this(1); } }
class D extends C { constructor(readonly s: string) { super(0); } }
console.log(D.create().n);
//! inherited-static-constructor

//# `this.x` in a static member that is called through a derived class reads the member `x` of the derived class
class C {
  static label = "C"; static limit: number | undefined = undefined;
  static show(): string { return this.label + this.name2() + String(this.limit) + this["label"]; }
  static name2(): string { return "c"; }
  static get title(): string { return `<${this.label}>`; }
  static set title(v: string) { console.log(this.label, v); }
  static arrow(): string { return (() => this.label)(); }
  static fallback(t: string = this.label): string { return t; }
  static taken(): string { const { label, title } = this; return label + title; }
  static feed(n: number): number | undefined { return n; }
  static fed(): number { return (this.feed(3) ?? 100) + 1; }
  static *items(): Generator<string> { yield this.label; yield this.name2(); }
}
class D extends C {
  static override label = "D"; static override limit = 7; static override name2(): string { return "d"; }
  static override feed(n: number | string, more?: number): number { return typeof n === "string" ? 0 : n * 2 + (more ?? 0); }
}
class E extends D {}
console.log(C.show(), D.show(), E.show()); console.log(D.title, D.arrow(), D.fallback(), D.fallback("x"), D.taken());
E.title += "!"; console.log(C.fed(), D.fed(), [...D.items()].join());
//= CcundefinedC Dd7D Dd7D
//= <D> D D x D<D>
//= D <D>!
//= 4 7 D,d

//# a static field that each class has of its own is written through `this`; one that it only inherits is not
class C { static n = 1; static xs: number[] = []; static bump(): number { this.n++; this.xs.push(this.n); return this.n; } }
class D extends C { static override n = 5; }
console.log(D.bump(), D.bump(), C.bump(), C.xs.join());
//= 6 7 2 6,7,2

//# an inherited static method writes a field on the selected constructor
class C { static n = 1; static bump(): void { this.n++; } }
class D extends C {}
D.bump();
console.log(C.n, D.n);
//= 1 2

//# a private name of the declaring class, which the derived class has not
class C { static #n = 1; static read(): number { return this.#n; } }
class D extends C {}
console.log(C.read()); console.log(D.read());
//! static-receiver-rebinding

//# an inherited static method calls the derived implementation and discards its result
class C { static f: (n: number) => void = n => console.log(n); static run(): void { this.f(1); } }
class D extends C { static override f = (n: number): number => n; }
C.run(); D.run();
//= 1

//# The constructor of the derived class may be overloaded or have optional parameters
class P {
  constructor(readonly a: number, readonly b?: string) {}
  static make(a: number, b?: string): P { return new this(a, b); }
  show(): string { return `${this.a}:${this.b ?? "-"}`; }
}
class Q extends P { constructor(a: number, b = "q", readonly c = true) { super(a, b); } override show(): string { return super.show() + this.c; } }
class R extends P {
  constructor(a: string); constructor(a: number | string, b?: string);
  constructor(a: number | string, b?: string) { super(typeof a === "number" ? a : 0, b); }
}
class S extends P { constructor() { super(9, "s"); } }
class T extends P { rest: number; constructor(a: number, b?: string, ...more: number[]) { super(a, b); this.rest = more.length; } override show(): string { return super.show() + this.rest; } }
console.log(P.make(1).show(), Q.make(2).show(), Q.make(2, "x").show(), R.make(3, "r").show(), S.make(1).show(), T.make(4).show());
//= 1:- 2:qtrue 2:xtrue 3:r 9:s 4:-0

//# a derived constructor accepts the entire argument type of its inherited factory
class C { constructor(readonly n: number) {} static create(): C { return new this(1); } static made(): new (n: number) => C { return this; } }
class D extends C { constructor(readonly v: number | string) { super(typeof v === "number" ? v + 1 : 0); } }
console.log(D.create().n, new (D.made())(3).n);
//= 2 4

//# such a parameter takes what the body constructs `this` with
class C { constructor(readonly n: number) {} static create(): C { return new this(1); } }
class D extends C { constructor(readonly v: number | string) { super(typeof v === "number" ? v + 1 : 0); } }
console.log(D.create().n);
//= 2

//# level 4 an inherited factory cannot construct an abstract class
class C { static make(): C { return new this(); } }
abstract class D extends C {}
D.make();
//! inherited-static-constructor

//# level 3 `this` is the class named in the call also in a static method with type parameters of its own
// spec: CMP-HIL-014(1)
class C { static tag = "c"; static join<T>(x: T, f: (x: T) => string): string { return this.tag + f(x); } }
class D extends C { static override tag = "d"; }
console.log(C.join(1, n => String(n)), D.join("a", s => s), D.join<boolean>(true, b => String(!b)));
const join = D.join;
try { join(2, n => String(n * 2)); } catch (e) { console.log(e instanceof TypeError); }
console.log(D.join(2, n => String(n * 2)));
//= c1 da dfalse
//= true
//= d4

//# The same holds for a static member of a generic class
class Box<T> { static tag = "box"; static show(): string { return this.tag + this.inner(); } static inner(): string { return "i"; } constructor(readonly value: T) {} }
class Num extends Box<number> { static override tag = "num"; }
class Gen<T> extends Box<T> { static override inner(): string { return "g"; } }
console.log(Box.show(), Num.show(), Gen.show());
//= boxi numi boxg

//# The same holds in the code of a library
import { D, run } from "Lib/lib.ts";
console.log(run(), D.own(), D.own2() instanceof D);
//@ Lib/lib.ts
export class C { static tag = "c"; static show(): string { return this.tag; } static make(): C { return new this(); } }
export class D extends C { static override tag = "d"; static own(): string { return this.show(); } static own2(): C { return D.make(); } }
export function run(): string { return C.show() + D.show(); }
//= cd d true

//# `this.m()` and `super.m()` in a static member pass their own `this` on
class A { static who(): string { return "A" + this.n; } static n = 1; static make(): A { return new this(); } }
class B extends A { static override n = 2; static override who(): string { return "B" + super.who(); } static mine(): string { return this.who(); } static made(): boolean { return this.make() instanceof B; } }
class C extends B { static override n = 3; static override who(): string { return "C" + super.who(); } }
console.log(A.who(), B.who(), C.who(), B.mine(), C.mine(), C.made());
//= A1 BA2 CBA3 BA2 CBA3 true

//# level 4 classes with static members remain at module scope
function f(): string { class A { static n = 1; static read(): number { return this.n; } } class B extends A {} return String(B.read()); }
console.log(f());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# an inherited static method returns the selected constructor
class C { static self(): typeof C { return this; } }
class D extends C {}
console.log(D.self() === D);
//= true

//# level 3 Reading a static method through a derived class does not bind this
// spec: CMP-HIL-014(1)
class B { constructor(readonly n: number) {} static tag = "b"; static make(n = 3): B { return new this(n); } static show(): string { return this.tag; } static shown(): string { const show = this.show; return show(); } }
class D extends B { static override tag = "d"; }
const f = B.make, g = D.make, h: () => B = D.make, show = D.show;
try { f(); } catch (e) { console.log(e instanceof TypeError); }
try { g(); } catch (e) { console.log(e instanceof TypeError); }
try { g(4); } catch (e) { console.log(e instanceof TypeError); }
try { h(); } catch (e) { console.log(e instanceof TypeError); }
try { show(); } catch (e) { console.log(e instanceof TypeError); }
try { D.shown(); } catch (e) { console.log(e instanceof TypeError); }
try { B.shown(); } catch (e) { console.log(e instanceof TypeError); }
console.log(B.make() instanceof D, D.make() instanceof D, D.make(4).n, D.show(), B.show(), show === D.show);
const { show: taken } = D; try { taken(); } catch (e) { console.log(e instanceof TypeError); }
//= true
//= true
//= true
//= true
//= true
//= true
//= true
//= false true 4 d b true
//= true

//# The same rule applies to a receiver value of exact type `typeof D`
class C { name(): string { return "C"; } static create(): C { return new this(); } }
class D extends C { override name(): string { return "D"; } }
function make(k: typeof D): C { return k.create(); }
console.log(make(D).name());
//= D

//# A static member independent of `this` remains reachable through derived classes
class C { static four(): number { return 4; } }
class D extends C {}
console.log(D.four());
//= 4

//# library and values, library members through a value of a derived type are the values
const m: Pick<Math, "abs" | "PI"> = { abs: (x: number): number => { console.log("abs"); return 42; }, PI: 3 };
const c: Pick<Console, "log"> = { log: (...xs: unknown[]): void => { console.log("log " + xs.length); } };
console.log(Math.abs(-1), m.abs(-1), m.PI);
c.log("a", "b");
//= abs
//= 1 42 3
//= log 2

//# a class … named by name (`C`, a class alias
class C { static f(): number { return 1; } }
const K = C;
console.log(C.f()); console.log(K.f());
//= 1
//= 1

//# enum, namespace … named by name
enum E { A = 2 }
namespace N { export function f(): number { return 3; } }
console.log(E.A); console.log(N.f());
//= 2
//= 3

//# one field per class, per isolate, whatever the instantiations
class Box<T> { static made = 0; constructor(readonly v: T) { Box.made++; } }
new Box(1); new Box("a");
console.log(Box.made);
//= 2

//# Static state or static constants
class Box<T> { static readonly size = 1 + 2; constructor(readonly v: T) {} }
console.log(Box.size);
//= 3

//# a generic class can inherit a field from a closed generic base
class Box<T> { items: T[] = []; }
class Numbers extends Box<number> {}
class Q<T> extends Numbers { extra: T[] = []; }
console.log(new Q<string>().items.length);
//= 0

//# a generic class can initialize a closed generic base
class Box<T> { item: T; constructor(item: T) { this.item = item; } } class Numbers extends Box<number> { constructor() { super(1); } } class Q<T> extends Numbers { tag: T; constructor(tag: T) { super(); this.tag = tag; } } console.log(new Q<string>("q").item);
//= 1

//# Called through the class, with no type arguments of the class (`Box.of(1)`, `Box.count`)
class Box<T> {
  private static made = 0;
  static of(n: number): Box<number> { Box.made++; return new Box(n); }
  static get count(): number { return Box.made; }
  constructor(readonly v: T) {}
}
console.log(Box.of(1).v); console.log(Box.count);
//= 1
//= 1

//# its type arguments are written or inferred at the call (`Pipeline.start<number>()`, `LinkedList.from(items)`)
class Pipeline<T> { readonly items: T[] = []; static start<U>(): Pipeline<U> { return new Pipeline<U>(); } }
class LinkedList<T> { constructor(readonly items: readonly T[]) {} static from<U>(items: readonly U[]): LinkedList<U> { return new LinkedList(items); } }
console.log(Pipeline.start<number>().items.length); console.log(LinkedList.from(["a", "b"]).items.length);
//= 0
//= 2

//# level 3 in a generic class or a closed one
class Lists { static first<T>(xs: readonly T[]): T { return xs[0]!; } }
console.log(Lists.first(["a"])); console.log(Lists.first<number>([2]));
//= a
//= 2

//# An importer calls a static method of a generic class without class type arguments
import { Box } from "Lib/lib.ts";
console.log(Box.one().v); console.log(Box.of("b").v);
//@ Lib/lib.ts
export class Box<T> { constructor(readonly v: T) {} static of<U>(v: U): Box<U> { return new Box(v); } static one(): Box<number> { return new Box(1); } }
//= 1
//= b

//# Static and instance methods take their own written or inferred type arguments
import { Lib } from "Lib/lib.ts";
console.log(Lib.id<number>(1)); console.log(Lib.id("a"));
const l = new Lib();
console.log(l.same<number>(1)); console.log(l.same("a"));
//@ Lib/lib.ts
export class Lib { static id<T>(v: T): T { return v; } same<T>(v: T): T { return v; } }
//= 1
//= a
//= 1
//= a

//# statics, a derived class's static member of the same name is its own
class B { static n = 1; static f(): string { return "B"; } }
class D extends B { static override n = 2; static override f(): string { return "D"; } }
D.n = 5;
console.log(B.n, D.n, B.f(), D.f());
//= 1 5 B D

//# statics, a static member does not name the class's type parameter
class Box<T> { static v: T | undefined; }
//! TS2302

//# a library exports a generic class with a generic method that another class overrides, and a class with a base that has one
import { Box, Tagged, Named, make } from "Lib/lib.ts";
const b: Box<number> = new Tagged(4);
console.log(b.pair("a"), new Box(1).pair(true), new Named(2).pair(3), make().pair("z"));
class Mine extends Tagged {} const m: Box<number> = new Mine(7); console.log(m.pair([1].length));
//@ Lib/lib.ts
export class Box<K extends string | number> { constructor(readonly k: K) {} pair<T extends string | number | boolean>(x: T): string { return `box ${this.k} ${x}`; } }
export class Tagged extends Box<number> { override pair<T extends string | number | boolean>(x: T): string { return `tagged ${this.k + 1} ${x}`; } }
export class Named extends Tagged { override pair<T extends string | number | boolean>(x: T): string { return `named ${super.pair(x)}`; } }
class Hidden extends Box<string> { override pair<T extends string | number | boolean>(x: T): string { return `hidden ${this.k} ${x}`; } }
export function make(): Box<string> { return new Hidden("h"); }
//= tagged 5 a box 1 true named tagged 3 3 hidden h z
//= tagged 8 1

//# level 2 Refused for defining a class inside a function — A destructuring assignment to static members
let log = "";
class R { static a = 0; static b?: number = 0; static #p = 1; static get c(): number { return this.a * 10; } static set c(v: number) { log += "c" + v; this.a = v; }
  static swap(): void { [this.a, R.#p] = [R.#p, this.a]; } static p(): number { return R.#p; } static ["k k"] = 0; }
class S extends R { static rest: number[] = []; static o: { b: number } = { b: 0 }; static own: string | number = ""; }
({ x: R.a, y: R.b = 7 } = { x: 1, y: undefined } as { x: number; y?: number }); console.log(R.a, R.b);
[R.c, S.own] = [4, "s"]; console.log(R.a, R.c, log, S.own);
R.swap(); console.log(R.a, R.p());
[R["k k"], ...S.rest] = [1, 2, 3]; console.log(R["k k"], S.rest);
({ a: R.a, ...S.o } = { a: 9, b: 1 }); console.log(R.a, S.o);
for (R.a of [1, 2, 3]) log += R.a; console.log(log, R.a);
function f(): number { class L { static n = 0; static m = 1; } [L.n, L.m] = [L.m, 5]; return L.n * 10 + L.m; }
console.log(f());
namespace N { export class Q { static z = 1; } } [N.Q.z] = [3]; console.log(N.Q.z);
const K: typeof R = R; [K.a] = [44]; console.log(R.a);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# project A library's static member reads, calls and constructs what the class it is reached through has
import { Model, Ref } from "Lib/lib.ts";
class User extends Model { static override table = "users"; static override columns = ["id", "name"]; static override wrap(s: string): string { return `[${s}]`; } static override get tag(): string { return "U" + this.columns.length; } constructor(id: number) { super(id); } hi() { return "hi " + this.id; } }
class Post extends Model { static override readonly kind = "post"; static override limit: number = 5; }
class Admin extends User { static override table = "admins"; }
console.log(User.query(), "|", Model.query(), "|", Post.query());
console.log(User.make(3), Model.make(4), Post.make(5) instanceof Post);
console.log(User.label, Post.label, Model.label); console.log(User.twice("x"), Post.twice("y"));
console.log(User.query()); User.table = "u2"; console.log(User.query(), User.near?.name ?? "-", User.describe()); User.log("q"); Post.log("q");
//@ Lib/lib.ts
export class Ref { constructor(public name: string) {} }
export class Model {
  static table = "none"; static columns: string[] = []; static readonly kind: string = "model"; static limit = 1; static near: Ref | null = null;
  private static calls = 0;
  constructor(public id: number) {}
  static wrap(s: string): string { return s; }
  static get tag(): string { return "M"; }
  static query(): string { const max = this.limit;  return this.wrap(`from ${this.table}`) + this.columns.join() + ":" + max + this.kind + this.tag; }
  static make(id: number): Model { const m = new this(id + this.limit); return m; }
  static get label(): string { return this.table + "/" + this.query(); }
  static twice(s: string): string { return s.length > 3 ? s : this.twice(s + s) + this.kind; }
  static describe(): string { for (const c of this.columns) { if (c === "name") return this.near === null ? "null" : this.near.name; } return "no"; }
  static log(s: string): void { console.log(this.table, s); }
}
//= [from users]id,name:1modelU2 | from none:1modelM | from none:5postM
//= User { id: 4 } Model { id: 5 } true
//= users/[from users]id,name:1modelU2 none/from none:5postM none/from none:1modelM
//= xxxxmodelmodel yyyypostpost
//= [from users]id,name:1modelU2
//= [from u2]id,name:1modelU2 - null
//= u2 q
//= none q

//# alone project, so does one of an abstract class, an asynchronous one, and one reached through a class that inherits the member
import { Repo } from "Lib/lib.ts";
class Users extends Repo { static override entity = "user"; static override key(n: number): string { return "u" + n; } }
console.log(Users.path(1), Repo.path(2)); console.log(await Users.load(3)); 
let who = Users; console.log(who.path(4));
class Bad extends Repo { static override entity = "bad"; }
class Worse extends Bad {} console.log(Worse.path(9));
//@ Lib/lib.ts
export abstract class Repo {
  static entity = "none";
  static key(n: number): string { return "k" + n; }
  static path(n: number): string { return "/" + this.entity + "/" + this.key(n); }
  static async load(n: number): Promise<string> { await Promise.resolve(1); return "loaded " + this.path(n); }
  
}
//= /user/u1 /none/k2
//= loaded /user/u3
//= /user/u4
//= /bad/k9

//# project A variable that holds the class reaches the member as the class does
import { R } from "Lib/lib.ts";
class U extends R { static override e = "u"; }
for (const p of U.mk()) console.log(p instanceof U); console.log(U.one() instanceof U); let w = U; console.log(w.one() instanceof U, w.t(), w.g); function f(k: typeof U) { return k.t() + k.g; } console.log(f(U)); const o = { K: U }; console.log(o.K.t(), o.K.g);
//@ Lib/lib.ts
export class R { static e = "none"; constructor(public n: number) {} static *mk(): Generator<R> { yield new this(1); } static one(): R { return new this(2); } static t(): string { return this.e; } static get g(): string { return "g" + this.e; } }
//= true
//= true
//= true u gu
//= ugu
//= u gu

//# project Two libraries, one over the other
import { Mid } from "Mid/mid.ts"; import { A } from "Lib/lib.ts";
class C extends Mid { static override e = "c"; } class D extends Mid { static override f(x: number) { return "D" + x + this.e; } }
console.log(C.show(), D.show(), Mid.show(), A.show(), C.up(), D.up());
class Q extends A { static override e = "q"; static again() { return Q.show() + "!"; } } console.log(Q.again());
//@ Lib/lib.ts
export class A { static e = "a"; static f(x: number): string { return "f" + x; } static show(): string { return this.e + this.f(1); } }
//@ Mid/mid.ts
import { A } from "Lib/lib.ts";
export class Mid extends A { static override e: string = "mid"; static up(): string { return "up" + this.e; } static override f(x: number): string { return "m" + x + this.e; } static now(): string { return Mid.show(); } }
//= cm1c midD1mid midm1mid af1 upc upmid
//= qf1!

//# level 4 A static override must establish the first item before using it
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { A, K } from "Lib/lib.ts";
interface P { x: number }
class B extends A { static override v: number | null = 3; static override ks = [new K(1), new K(2)]; static override pick(k: K | null): K | null { return k ?? this.ks[0]!; } static override done() { console.log("done B"); } }
class C extends A { static override get v(): number { return 9; } static override flag: true = true; }
class Z extends A { private constructor() { super(); } static override v = 1; }
console.log(B.sum(), C.sum(), A.sum(), Z.sum()); B.end(); C.end(); console.log(B.flag2, C.flag2); console.log(B.fin(null)?.n, C.fin(new K(8))?.n);
class E extends B { static override v = 4; } console.log(E.sum());
//@ Lib/lib.ts
export class K { constructor(public n: number) {} }
export class A { static v: number | null = null; static ks: K[] = []; static flag: boolean = false; static pick(k: K | null): K | null { return k; } static done(): void { console.log("done A"); }
 static sum(): number { let t = this.v ?? 100; if (this.v !== null) t += this.v; for (const k of this.ks) t += k.n; return t; } static end(): void { this.done(); } static get flag2(): string { return this.flag ? "yes" : "no"; } static fin(k: K | null): K | null { return this.pick(k); } }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 project Members of other forms: a getter for a field, a class, an absent value, a function without a result
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { A, K } from "Lib/lib.ts";
interface P { x: number }
class B extends A { static override v: number | null = 3; static override ks = [new K(1), new K(2)]; static override pick(k: K | null): K | null { return k ?? this.ks[0]!; } static override done() { console.log("done B"); } }
class C extends A { static override get v(): number { return 9; } static override flag: true = true; }
class Z extends A { private constructor() { super(); } static override v = 1; }
console.log(B.sum(), C.sum(), A.sum(), Z.sum()); B.end(); C.end(); console.log(B.flag2, C.flag2); console.log(B.fin(null)?.n, C.fin(new K(8))?.n);
class E extends B { static override v = 4; } console.log(E.sum());
//@ Lib/lib.ts
export class K { constructor(public n: number) {} }
export class A { static v: number | null = null; static ks: K[] = []; static flag: boolean = false; static pick(k: K | null): K | null { return k; } static done(): void { console.log("done A"); }
 static sum(): number { let t = this.v ?? 100; if (this.v !== null) t += this.v; for (const k of this.ks) t += k.n; return t; } static end(): void { this.done(); } static get flag2(): string { return this.flag ? "yes" : "no"; } static fin(k: K | null): K | null { return this.pick(k); } }
//= 9 18 100 2
//= done B
//= done A
//= no yes
//= 1 8
//= 11

//# alone project, in a generator, in a nested function, and with an argument left out
import { A, Row } from "Lib/lib.ts";
class B extends A { static override list = [1, 2]; static override q(x: number = 7): number { return x * 2; } static override tag(s?: string): string { return "B" + (s ?? "?"); } static override fromRow(r: Row): A { return new B(r.n + 1); } hi() { return 1; } }
class C extends A { static override list = [5]; static override q(): number { return 50; } }
for (const n of B.gen()) console.log(n); for (const n of C.gen()) console.log(n); console.log(B.lam(), C.lam()); console.log(B.opt(), C.opt(), A.opt()); console.log(B.tags(), C.tags());
console.log(B.rows([new Row(1), new Row(2)]).map(a => a instanceof B), B.deep(), C.deep()); console.log(B.later()(), C.later()());
for await (const s of B.ag()) console.log(s);
//@ Lib/lib.ts
export class Row { constructor(public n: number) {} }
export class A { static list: number[] = []; constructor(public n: number) {}
 static *gen(): Generator<number> { for (const x of this.list) yield x + this.q(x); yield this.q(); }
 static lam(): number[] { return [1].map(x => x + this.list.length); } static q(x = 1): number { return x; } static opt(): number { return this.q() + this.q(3); } static tag(s?: string): string { return "A" + (s ?? "-"); } static tags(): string { return this.tag() + this.tag("t"); }
 static fromRow(r: Row): A { return new A(r.n); } static rows(rs: Row[]): A[] { return rs.map(r => this.fromRow(r)); }
 static deep(): string { return [1, 2].map(a => [3].map(b => a + b + this.q(a)).join()).join("|") + this.tag(); } static later(): () => number { return () => this.q(9) + this.list.length; }
 static async *ag(): AsyncGenerator<string> { yield this.tag("1"); await Promise.resolve(1); yield this.tag(); } }
//= 3
//= 6
//= 14
//= 55
//= 50
//= [3] [2]
//= 20 100 4
//= B?Bt A-At
//= [true, true] 6|9B? 54|55A-
//= 20 51
//= B1
//= B?

//# project, static writes on a subclass leave its inherited object available
import { A } from "Lib/lib.ts";
class B extends A { }
console.log(B.count(), B.wide(), A.size, B.size);
//@ Lib/lib.ts
export class A { static size = 1; static at = { x: 1 }; static count(): number { this.size = 2; return this.size; } static wide(): number { return this.at.x; } }
//= 2 1 1 2

//# alone project, with promises, lists of lists and a class of several constructors in a map
import { Model } from "Lib/lib.ts";
class Tag { constructor(n: string); constructor(n: string, w: number); constructor(readonly n: string, readonly w: number = 1) {} }
class Post extends Model { static override async before(): Promise<void> { console.log("before"); } static override groups(): string[][] { return [["a", "b"], ["c"]]; } static override async size(): Promise<number> { return 3; } }
const kinds = new Map([["tag", Tag]]);
const make = (n: string, w?: number) => { const K = kinds.get("tag"); if (K === undefined) throw new Error("no tag constructor"); return w === undefined ? new K(n) : new K(n, w); };
console.log(Post.names().map(n => make(n, n.length).w), make("z"), await Post.total(), await Model.total());
await Post.run(); await Model.run();
for (const [i, g] of Post.each()) console.log(i, ...g);
//@ Lib/lib.ts
export class Model {
  static groups(): string[][] { return [[]]; }
  static async size(): Promise<number> { return 0; }
  static async before(): Promise<void> { await Promise.resolve(1); }
  static async run(): Promise<void> { await this.before(); console.log("ran"); }
  static names(): string[] { return this.groups().flat(); }
  static async total(): Promise<number> { const [a, b] = await Promise.all([this.size(), this.size()]); return a + b; }
  static *each(): Generator<[number, string[]]> { for (const [i, g] of this.groups().entries()) yield [i, g]; }
}
//= [1, 1, 1] Tag { n: "z", w: 1 } 6 0
//= before
//= ran
//= ran
//= 0 a b
//= 1 c

//# project A variable or member that holds the class gives a library's static member that class to construct
import { R } from "Lib/lib.ts";
class U extends R { }
let w = U; const o = { k: U }; console.log(w.one() instanceof U, o.k.one() instanceof U, U.one() instanceof U, R.one() instanceof U);
//@ Lib/lib.ts
export class R { constructor(public n: number) {} static one(): R { return new this(2); } }
//= true true true false

//# static super reads the lexical base while this reads the selected class
class A { static n = 1; }
class B extends A {}
class C extends B {
  static override n = 3;
  static pair(): string { const base = () => super.n; return `${base()} ${this.n}`; }
}
class D extends C { static override n = 4; }
console.log(C.pair(), D.pair());
B.n = 2;
console.log(C.pair(), D.pair(), A.n);
//= 1 3 1 4
//= 2 3 2 4 1

//# static super reads a library field and calls a library getter with the derived receiver
import { A } from "Lib/a.ts";
class B extends A { static override n = 2; static read(): void { console.log(super.n, super.current, this.n); } }
class C extends B { static override n = 3; }
B.read(); C.read();
//@ Lib/a.ts
export class A { static n = 1; static get current(): number { return this.n; } }
//= 1 2 2
//= 1 3 3
