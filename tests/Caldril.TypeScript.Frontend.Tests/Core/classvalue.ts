//# class alias, an alias is another name of its class
class Point {
  static count = 0;
  constructor(readonly x: number, readonly y: number) {
    Point.count++;
  }
  static origin(): Point {
    return new Point(0, 0);
  }
  sum(): number {
    return this.x + this.y;
  }
}
class Labelled extends Point {}
const P = Point;
const Q = (P);
const L: typeof Labelled = Labelled;
function make(): Point {
  return new Q(2, 3);
}
const o = P.origin();
const p = make();
console.log(`${o.sum()} ${p.sum()} ${P.count} ${Q.count}`);
const l = new L(1, 1);
console.log(`${l instanceof P} ${p instanceof L} ${l.sum()}`);
function inner(): number {
  const Local = Point;
  return Local.origin().x + Local.count;
}
console.log(inner());
//= 0 5 2 2
//= true false 2
//= 4

//# class alias, an alias of a library class is used by a function and another file
import { ascii, letters } from "./text.ts";
console.log(letters("a1 b2 c3!"));
console.log(ascii.isAsciiDigit(55));
//@ text.ts
import * as chars from "Chars/ascii.ts";
export const ascii = chars.Text;
export function letters(text: string): number {
  let n = 0;
  for (const ch of text) {
    if (ascii.isAsciiAlpha(ch.codePointAt(0) ?? 0)) n++;
  }
  return n;
}
//@ Chars/ascii.ts
export class Text {
    static isAsciiAlpha(code: number): boolean { return (code | 32) >= 97 && (code | 32) <= 122; }
    static isAsciiDigit(code: number): boolean { return code >= 48 && code <= 57; }
}
//= 3
//= true

//# class alias, exported alias resolves to the original class
import { P } from "Shapes/facade.ts";
import { Point } from "Shapes/point.ts";
function isPoint(value: unknown): boolean { return value instanceof P; }
P.n++;
console.log(P === Point, Point.n, isPoint(new P()));
//@ Shapes/point.ts
export class Point { static n = 1; }
//@ Shapes/facade.ts
import { Point } from "./point.ts";
export const P = Point;
//= true 2 true

//# level 2 Refused for defining a class inside a function — class expression, anonymous expression constructs at its use
function make(n: number) {
  let assigned: number;
  assigned = n;
  return new (class { value = ++assigned; })();
}
const C = class { value = 7; };
console.log(make(4).value, new C().value, new C() instanceof C, new C() instanceof (class {}));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — class expression, construction uses inner name after outer reassignment
function make(start: number) {
  return class Inner {
    value = ++start;
    next(): number { return new Inner().value; }
  };
}
let C = make(10);
const saved = C;
const x = new C();
C = make(20);
console.log(x.next(), new C().value, x instanceof C, x instanceof saved);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — class expression, loop evaluations keep their own self and iteration
const readers: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
  let n: number;
  n = i;
  const C = class Inner {
    value = n;
    read(): number { return this instanceof Inner ? this.value : -1; }
  };
  readers.push(() => new C().read());
}
console.log(readers[0](), readers[1](), readers[2]());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — class expression, named expression keeps its constructor and captured binding
class Item {}
function make(n: number) {
  return class Item {
    start = n;
    constructor(step: number) { n += step; }
    bump(): number { return ++n; }
    same(x: unknown): boolean { const Alias = Item; return x instanceof Alias; }
  };
}
const A = make(10);
const B = make(30);
const x = new A(2);
const y = new A(5);
const z = new B(1);
console.log(A === A, A === B, x.start, y.start, x.bump(), y.bump(), z.bump());
console.log(x instanceof A, x instanceof B, x.same(y), x.same(z), x instanceof Item);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# local class, block class shadows file class and captures field initializer
class C { value = 1; }
const outer = new C();
{
  let n = 5;
  class C { value = n; }
  const Alias = C;
  n = 8;
  console.log(new Alias().value, outer instanceof Alias, C === Alias);
}
console.log(outer instanceof C);
//= 8 false true
//= true

//# level 2 Refused for defining a class inside a function — local class, early indirect class read traps
function f(): void {
  function read(): void { console.log(C === C); }
  read();
  class C {}
}
f();
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — local class, escaping constructors share bindings and keep their brand
function make(n: number) {
  class Item {
    start = n;
    constructor(amount: number) { n += amount; }
    bump(): number { return ++n; }
    same(x: unknown): boolean { return x instanceof Item; }
  }
  return Item;
}
const A = make(10);
const B = make(30);
const x = new A(2);
const y = new A(5);
const z = new B(1);
console.log(A === A, A === B, x.start, y.start, x.bump(), y.bump(), z.bump());
console.log(x instanceof A, x instanceof B, x.same(y), x.same(z), z.same(x));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — local class, hoisted closure uses the class when called after declaration
function f(): number {
  function read(): number { return new C().n; }
  class C { n = 7; }
  return read();
}
console.log(f());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — local class, library function keeps its local class private
import { value } from "Local/factory.ts";
console.log(value(17));
//@ Local/factory.ts
export function value(n: number): number {
  class C { n = n; }
  const x = new C();
  return x instanceof C ? x.n : -1;
}
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — local class, loop block captures its iteration
const readers: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
  class Local { read(): number { return i; } }
  readers.push(() => new Local().read());
}
console.log(readers[0](), readers[1](), readers[2]());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — local class, static block owns its class binding
class Boot {
  static {
    let n = 3;
    class C { read(): number { return n; } }
    n++;
    console.log(new C().read());
  }
}
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# A named, non-generic TypeScript class in a value position has type `typeof C`
class C { static readonly four = 4; }
function f(k: typeof C): number { return k.four; }
console.log(f(C));
//= 4

//# A variable, field or parameter may instead declare `new (args...) => T`
class C { constructor(readonly n: number) {} }
class Holder { make: new (n: number) => C = C; }
const v: new (n: number) => C = C;
function p(k: new (n: number) => C): C { return new k(3); }
const h = new Holder();
console.log(new v(1).n); console.log(new h.make(2).n); console.log(p(C).n);
//= 1
//= 2
//= 3

//# A `const`…whose initializer is a name
class C { static readonly two = 2; }
const K = C;
class D extends K {}
console.log(D.two);
//= 2

//# optionally annotated with `typeof` of that same class
class C { static readonly two = 2; }
const K: typeof C = C;
class D extends K {}
console.log(D.two);
//= 2

//# a static call or read, `new`, `instanceof`, `extends`, another file's import of it
import { K } from "./k.ts";
class D extends K {}
console.log(K.f()); console.log(K.one); console.log(new K() instanceof K); console.log(new D() instanceof K); console.log(D.f());
//@ k.ts
class C { static readonly one = 1; static f(): string { return "f"; } }
export const K = C;
//= f
//= 1
//= true
//= true
//= f

//# alone it is inert (8.5, case 7)
import { K } from "./k.ts";
import { B } from "./b.ts";
console.log(new K() instanceof B);
//@ k.ts
import { B } from "./b.ts";
export const K = B;
//@ b.ts
import { K } from "./k.ts";
export class B { static { console.log("b"); } static make(): B { return new K(); } }
//= b
//= true

//# level 3 static state, inherited static construction uses the named class
// spec: CMP-HIL-014(1)
class Base {
  constructor(readonly n: number) {}
  static create(n: number): Base { return new this(n); }
  static get sample(): Base { return (() => new this(4))(); }
  static isBase(): boolean { return this === Base; }
  static factory(): new (n: number) => Base { return this; }
}
class Derived extends Base {
  constructor(n: number) { super(n * 2); }
}
const makeBase = (n: number) => Base.create(n);
const makeDerived = Derived.factory();
console.log(Derived.create(3).n, Derived.sample instanceof Derived, Derived.isBase(),
  makeBase(5) instanceof Derived, new makeDerived(6) instanceof Derived);
//= 6 true false false true

//# evaluates the constructor value and arguments in order
class C { constructor(readonly s: string) {} }
function k(): typeof C { console.log("constructor"); return C; }
function a(): string { console.log("argument"); return "fresh"; }
console.log(new (k())(a()).s);
//= constructor
//= argument
//= fresh

//# constructs a fresh instance of the selected class
class C {}
function make(f: new () => C): C { return new f(); }
const a = make(C); const b = make(C);
console.log(a instanceof C); console.log(a === b);
//= true
//= false

//# a constructor can accept its own class as an optional argument
class A { constructor(c?: typeof A) {} }
console.log(new A(A) instanceof A);
//= true

//# The arguments must enter the class constructor's parameters and its instance must enter the result slot
class B { readonly n: number = 7; }
class C extends B {}
const k: new (extra: string) => B = C;
console.log(new k("x").n);
//= 7

//# a constructor with optional, default or rest parameters fits a type that passes fewer, more or an array of them
class Opt { constructor(readonly a = 1, readonly b?: string, ...readonly_: number[]) { this.n = readonly_.length; } readonly n: number; }
const none: new () => Opt = Opt, one: new (a: number) => Opt = Opt, many: new (a: number, b: string, c: number) => Opt = Opt;
console.log(new none().a, new one(4).a, new many(1, "z", 3).b, new many(1, "z", 3).n);
class Skip { readonly text: string; constructor(a: number, b?: number, ...rest: number[]) { this.text = `${a} ${b} ${rest.length}`; } }
const all: new (first: number, ...xs: number[]) => Skip = Skip;
console.log(new all(1).text, new all(1, 2).text, new all(1, 2, 3, 4).text);
//= 1 4 z 1
//= 1 undefined 0 1 2 0 1 2 2

//# level 2 Refused for assigning a function that requires more arguments than callers supply — an array of arguments that is too short for the constructor traps
import { all } from "./skip.ts";
new all();
//@ skip.ts
class Skip { constructor(readonly a: number) {} }
export const all: new (...xs: number[]) => Skip = Skip;
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is 'typeof Skip' and the destination is 'new (...xs: number[]) => Skip'. Make the extra parameters optional or supply defaults.

//# level 4 a constructor alias cannot widen the array it receives for later mutation
class Bag { constructor(readonly v?: (number | string)[]) {} }
const k: new (v: number[]) => Bag = Bag;
const xs=[1]; const b = new k(xs); b.v?.push('a'); console.log(xs.join());
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]'. Write through the original type or make a separate copy.

//# a constructor alias may name a base signature
class A {} class B extends A {} const D: typeof A = B; console.log(new D() instanceof A);
//= true

//# an annotated constructor alias reads inherited static data
class C { static readonly n: number = 1; }
class D extends C {}
const k: typeof C = D;
console.log(k.n);
//= 1

//# A value of that type exposes the class's static members
class C { static n = 1; static f(): number { return 2; } }
let k: typeof C = C;
console.log(k.n); console.log(k.f());
//= 1
//= 2

//# The receiver is evaluated before its member
class C { static get n(): string { console.log("member"); return "n"; } }
function k(): typeof C { console.log("receiver"); return C; }
const n = k().n;
//= receiver
//= member

//# Each file-scope class has one constructor value per isolate
class C {}
const K = C;
function pass(k: typeof C): typeof C { return k; }
const list = [C]; const map = new Map<string, typeof C>([["c", C]]); const set = new Set<typeof C>([C]);
console.log(pass(C) === C); console.log(K === C); console.log(list[0] === C); console.log(map.get("c") === C); console.log(set.has(C)); console.log(set.has(pass(K)));
//= true
//= true
//= true
//= true
//= true
//= true

//# level 2 Refused for defining a class inside a function — A local class declaration … has one constructor value per evaluation
class Base {}
function make(): new () => Base { class L extends Base {} const a: new () => Base = L; const b: new () => Base = L; console.log(a === b); return a; }
const x = make(); const y = make();
console.log(x === y);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# A library tests an instance of a stored constructor
import { Part, matches, own } from "Lib/tests.ts";
console.log(matches(new Part(), Part), own({}));
//@ Lib/tests.ts
export class Part {}
export function matches(value: Part, c: new () => Part): boolean { return value instanceof c; }
export function own(value: object): boolean { const c: new () => Part = Part; return value instanceof c; }
//= true false

//# a class declaration inside a function is still rejected when the instance test is imported
import { is } from "Lib/lib.ts";
function make(): boolean { class L { constructor(readonly n: number) {} } return is(new L(1), L); }
console.log(make());
//@ Lib/lib.ts
export function is<T>(x: unknown, kind: new (size: number) => T): boolean { return x instanceof kind; }
//! Defining a class inside a function

//# true for its instances and those of classes derived from it, and it narrows `x` as TypeScript does
class A { readonly a = 1; } class B extends A {} class Z { readonly z = 1; }
function test(x: A | Z, c: new () => A): string { return x instanceof c ? `${x.a}` : "no"; }
console.log(test(new A(), A)); console.log(test(new B(), A)); console.log(test(new Z(), A));
//= 1
//= 1
//= no

//# (a variable, parameter, field or element of a construct signature type or `typeof C`)
class A {}
class H { c: new () => A = A; t: typeof A = A; }
let v: new () => A = A;
const h = new H(); const list: (new () => A)[] = [A];
function p(x: object, c: typeof A): boolean { return x instanceof c; }
const a: object = new A();
console.log(a instanceof v); console.log(p(a, A)); console.log(a instanceof h.c); console.log(a instanceof h.t); console.log(a instanceof list[0]!);
//= true
//= true
//= true
//= true
//= true

//# a linked constructor retains the identity of a hidden subclass
import { A, hidden } from "Lib/lib.ts";
const c = hidden();
const x: object = new A();
console.log(x instanceof c, new c() instanceof c, new c() instanceof A);
//@ Lib/lib.ts
export class A { readonly a = 1; }
class Hidden extends A {}
export function hidden(): new () => A { return Hidden; }
//= false true true

//# accepted forms, an overloaded constructor value fills a rest parameter
class Sum {
  total: number;
  constructor(a: number);
  constructor(a: number, b: number);
  constructor(a: number, ...rest: number[]) { this.total = a + rest.length * 10 + (rest.length > 0 ? rest[0] - 1 : 0); }
}
const one: new (a: number) => Sum = Sum, two: new (a: number, b: number) => Sum = Sum;
console.log(new one(1).total, new two(1, 2).total);
//= 1 12

//# a value only where a construct signature type is expected (`f(C)` for `c: new (n: number) => C`, `const k: new () => C = C`)
class C { readonly text: string; constructor(); constructor(n: number); constructor(s: string); constructor(v?: number | string) { this.text = v === undefined ? "none" : `${v}`; } }

function f(c: new (n: number) => C): string { return new c(3).text; }
const k: new () => C = C;
console.log(f(C)); console.log(new k().text);
//= 3
//= none

//# an argument the implementation does not take is dropped
class C { readonly text: string; constructor(); constructor(n: number); constructor(n?: number) { this.text = n === undefined ? "none" : `${n}`; } }
const k: new (n: number, extra: string) => C = C;
console.log(new k(1, "x").text);
//= 1

//# the expected type may have a rest parameter
class C { readonly n: number; constructor(); constructor(...xs: number[]); constructor(...xs: number[]) { this.n = xs.length; } }
const k: new (...xs: number[]) => C = C;
console.log(new k(1, 2).n);
class Tail { readonly text: string; constructor(a: number); constructor(a: number, ...rest: string[]); constructor(a: number, ...rest: (number | string)[]) { this.text = a + ":" + rest.join("|"); } }
const t: new (a: number, b: string, ...rest: string[]) => Tail = Tail;
console.log(new t(1, "x", "y", "z").text, new t(1, "q").text);
//= 2
//= 1:x|y|z 1:q

//# Static access resolves to the original owner
import { K } from "Lib/lib.ts";
console.log(K.f()); console.log(K.one); console.log(new K().two);
//@ Lib/lib.ts
class C { static readonly one = 1; static f(): string { return "f"; } readonly two = 2; }
export { C };
export const K = C;
//= f
//= 1
//= 2

//# a value read uses that class’s constructor getter
import { C, K } from "Lib/lib.ts";
const list = [K];
console.log(list[0] === C); console.log(new list[0]!().two);
//@ Lib/lib.ts
class C { static readonly one = 1; static f(): string { return "f"; } readonly two = 2; }
export { C };
export const K = C;
//= true
//= 2

//# level 4 a function cannot define a class that captures a later declaration
function f() { const C = class { value = n; }; const n = 1; }
function b(): number { class G { g(): number { return x; } } function mk(): number { return new G().g(); } const x: number = mk(); return x; }
function c(): number { const h: () => number = () => new G().g(); class G { g(): number { return x; } } const y = h(); const x = 1; return x + y; }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# A variable a local class captures whose type excludes absence must be definitely assigned
function f(): void {
  let n: number;
  class C { read(): number { return n; } }
}
//! TS2454

//# level 2 Refused for defining a class inside a function — A named class may be declared in a function body or a lexical block
function f(): number { class L { readonly n = 1; } return new L().n; }
console.log(f());
{ class M { readonly n = 2; } console.log(new M().n); }
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — Its binding exists on entry to the block
function f(): number {
  const make = () => new L().n;
  class L { readonly n = 1; }
  return make();
}
console.log(f());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — An indirect read before initialization traps
function f(): number {
  const make = () => new L().n;
  const n = make();
  class L { readonly n = 1; }
  return n;
}
console.log(f());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a local class reads a variable that gets its value after the class
function f(): number { let x: number; class L { read(): number { return x; } } x = 3; return new L().read(); }
console.log(f());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class in a function may be abstract
function make(factor: number) {
  abstract class Shape { abstract area(): number; scaled(): number { return this.area() * factor; } }
  class Square extends Shape { constructor(readonly side: number) { super(); } area(): number { return this.side * this.side; } }
  const shape: Shape = new Square(3);
  console.log(shape.scaled(), shape instanceof Shape);
  return Shape;
}
const Two = make(2), Three = make(3);
class Unit extends Three { area(): number { return 1; } }
console.log(new Unit().scaled(), new Unit() instanceof Three, new Unit() instanceof Two);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.

//# level 2 Refused for defining a class inside a function — the constructor of a class in a function has optional, default and rest parameters
function make(k: number) {
  return class {
    text: string;
    constructor(a: number, b?: string, c = k, ...rest: number[]) { this.text = `${a} ${b ?? "-"} ${c} ${rest.length}`; }
  };
}
const C = make(10);
let D = make(20);
console.log(new C(1).text, new C(1, "s").text, new C(1, undefined, 5, 6, 7).text);
console.log(new D(1).text, new (make(30))(2, "t").text);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — the constructor of a class in a function has overloads
function make() {
  class Text {
    readonly text: string;
    constructor(x: number);
    constructor(x: string, times?: number);
    constructor(x: number | string, times = 1) { this.text = `${typeof x} ${x} ${times}`; }
  }
  return Text;
}
const A = make();
let B = make();
function second(C: typeof B): string { return new C("c", 3).text; }
class Fixed extends A { constructor() { super("fixed", 9); } }
console.log(new A(1).text, new B("b").text, second(A), new Fixed().text);
console.log(new A(1) instanceof A, new A(1) instanceof B, new Fixed() instanceof A);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.

//# level 4 the scope restriction applies to overloaded local constructors
function f(): string {
  class C { constructor(x: number); constructor(x: string); constructor(readonly x: number | string) {} }
  const make: new (x: string) => C = C;
  return String(new make("a").x);
}
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — the base class of a class in a function is generic, derived, or has statics, and may be named by an alias
interface Named { readonly name: string }
class Top { constructor(readonly a: number, readonly b = 2) {} sum(): number { return this.a + this.b; } }
class Middle extends Top implements Named { readonly name = "middle"; override sum(): number { return super.sum() + 1; } }
class Pair<T> { constructor(readonly first: T, readonly second?: T) {} }
class Counted { static made = 4; static { Counted.made++; } readonly n = Counted.made; }
const Alias = Middle;
function f(k: number): void {
  class One extends Alias { constructor() { super(k); } }
  class Two extends Pair<number> { total(): number { return this.first + (this.second ?? k); } }
  class Three extends Counted { more = this.n + k; }
  class Four extends RangeError { constructor(text: string) { super(text + k); } }
  console.log(new One().sum(), new One().name, new One() instanceof Top);
  console.log(new Two(1).total(), new Two(1, 2).total(), new Three().more);
  try { throw new Four("at "); } catch (e) { console.log(e instanceof Four, e instanceof RangeError ? e.message : ""); }
}
f(10);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class extends a class in a function, or a class expression: each evaluation is a base of its own
function make(k: number) {
  const Base = class { constructor(readonly v = k) {} };
  class Derived extends Base { twice(): number { return this.v * 2 + k; } }
  class Last extends Derived { override twice(): number { return super.twice() + 1; } }
  return Last;
}
const One = make(1), Two = make(2);
class Outside extends Two { z = this.twice(); }
console.log(new One().twice(), new Two(5).twice(), new Outside().z, new Outside(1).z);
console.log(new Outside() instanceof Two, new Outside() instanceof One);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.

//# level 2 Refused for defining a class inside a function — a class in a function has static fields of any type, set in source order with its static blocks
function make(k: number) {
  const log: string[] = [];
  class Counter {
    static readonly first = [k, k + 1];
    static count = Counter.first.length;
    static label: string | undefined;
    static { this.count += k; Counter.label = "L" + k; const t = this.first[0]; log.push("block " + t); }
    static last = new Counter(7);
    constructor(readonly n: number) { Counter.count += 10; }
  }
  return { Counter, log };
}
const { Counter: A, log } = make(2);
const { Counter: B } = make(5);
A["count"]++;
console.log(A.count, B.count, A.label, B.label, log.join(), A.first.join(), A.last.n);
console.log(A.last instanceof A, B.last instanceof A);
const C = class { static xs = [1]; static { this.xs.push(2); } static mk = () => new this(); static n = this.xs.length; v = 3; };
console.log(C.xs.join(), C.mk().v, C.n);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class in a function has static methods and accessors, which use its own evaluation
function make(k: number) {
  return class Tally {
    static count = 0;
    static #step = k;
    static next(times = 1): number { Tally.count += this.#step * times; return this.count; }
    static make(): Tally { return new this(); }
    static get twice(): number { return this.count * 2; }
    static set twice(value: number) { this.count = value / 2; }
    read(): number { return Tally.next(); }
  };
}
const A = make(1), B = make(10);
console.log(A.next(), A.next(3), B.next(), A.twice, B.twice);
A.twice = 100; A.twice += 4;
console.log(A.count, A.make().read(), B.make().read(), A.make() instanceof A, A.make() instanceof B);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class that extends a class in a function reaches its static members
function make() {
  class Base { static v = [1]; static add(x: number): number { Base.v.push(x); return Base.v.length; } }
  const Named = Base;
  class Derived extends Named { static z = super.add(3); static again(): number { return super.v.length + super.add(1); } }
  return Derived;
}
const One = make(), Two = make();
class Outside extends One { static own = Outside.add(9); }
console.log(One.z, One.again(), One.v.join(), Two.v.join(), Outside.own, Outside.v === One.v);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.

//# level 2 Refused for defining a class inside a function — a static field of a class in a function that is read before its initializer has run
function f(): void {
  class A { static { A.show(); } static x = [1]; static show(): void { console.log(A.x.length); } }
}
f();
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 4 a local class cannot supply a static method as a function value
function f(): number { class A { static m(): number { return 1; } } const g = A.m; return g(); }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a static method of a class in a function names type parameters: its own, or those around the class
function f<T>(t: T) {
  class S {
    static last: T = t; static #n = 0;
    static set cur(v: T) { S.last = v; S.#n++; } static get cur(): T { return S.last; }
    static keep(o: { x: T }, g = (z: T) => z) { return g(o.x); }
    static async wait<U>(u: U): Promise<[T, U]> { await Promise.resolve(); return [this.last, u]; }
    static *all(n: number) { for (let i = 0; i < n; i++) yield S.last; }
    static get writes() { return S.#n; }
  }
  return S;
}
const A = f(1), B = f("s"); A.cur = 5; A.cur += 2; A.cur++; B.cur += "t";
console.log(A.cur, B.cur, A.keep({ x: 3 }), B.keep({ x: "k" }, z => z + z), A.writes, B.writes);
console.log((await A.wait("u")).join(), (await B.wait(1)).join(), [...B.all(2)].join());
function opt() {
  class Opt<T> {
    static made = 0;
    private constructor(private readonly v: T | null) { Opt.made++; }
    static some<T>(v: T) { return new Opt<T>(v); }
    static none<T>(): Opt<T> { return new Opt<T>(null); }
    static count() { return this.made; }
    map<U>(g: (t: T) => U): Opt<U> { return this.v === null ? Opt.none<U>() : Opt.some(g(this.v)); }
    or(d: T) { return this.v ?? d; }
  }
  console.log(Opt.some(2).map(x => "n" + x).or("-"), Opt.none<number>().map(x => x + 1).or(9), Opt.count());
}
opt(); opt();
function pair<T>(t: T) {
  class P { static tag() { return "P"; } static of<U>(u: U) { return new Q(t, u); } }
  class Q<U> extends P { constructor(public a: T, public u: U) { super(); } static dup(x: number) { return this.tag() + super.tag() + x; } }
  return [Q.dup(2), P.of("q").u, Q.of(1).u].join();
}
console.log(pair("a"), pair(1));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a static method of a class in a function: the class is evaluated before the arguments
let log = "";
function g(x: string) { log += x; return x; }
function f(n: number) { class S { static id<T>(t: T, u?: T): T[] { return u === undefined ? [t] : [t, u]; } static plain(x: string) { return x + n; } } return S; }
console.log((log += "c", f(4)).plain(g("a")), (log += "d", f(4)).id(g("b"), "z").join(), log);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# a static method of a class in generic code has no overloads yet
function f<T>(t: T) { class A { static over(x: number): number; static over(x: string): string; static over(x: number | string) { return x; } } return A.over(1); }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Relying on a return type guaranteed only by an overload is not in Caldril at level 4. Use a single signature that describes the implementation.

//# level 2 Refused for defining a class inside a function — a private name of a class in a function is read on another object, and in a function or class inside it
function make(k: number) {
  class Acc {
    #v = k;
    static #made = 0;
    constructor(v?: number) { if (v !== undefined) this.#v = v; Acc.#made++; }
    get #double(): number { return this.#v * 2; }
    #add(n: number): this { this.#v += n; return this; }
    same(o: Acc): boolean { return o.#v === this.#v; }
    take(o: Acc): number { const t = o.#double; o.#v = 1; o.#v++; return t + o.#add(5).#v; }
    static has(o: object): boolean { return #v in o; }
    maker() { const self = this; return { f(o: Acc) { return o.#v + self.#v; } }; }
    inner(): number { const me = this; class In { read(o: Acc): number { return o.#v + me.#v + Acc.#made; } } return new In().read(new Acc(100)); }
  }
  return Acc;
}
const One = make(1), Two = make(2);
const a = new One(), b = new One(8), c = new Two();
console.log(a.same(b), a.same(new One()), a.take(b), a.maker().f(b), a.inner());
console.log(One.has(a), One.has(c), Two.has(c));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a private name on an object of another evaluation of the class
function make() { return class { #v = 1; same(o: this): boolean { return o.#v === this.#v; } }; }
const a = new (make())();
const b = new (make())();
console.log(a.same(b));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class declared directly in a case clause
function f(n: number): string {
  switch (n) {
    case 1: class A { static k = [n]; v = n; } return `a${new A().v}${A.k.length}`;
    default: class B { constructor(readonly z = 5) {} } const b = new B(); return `b${b.z}`;
  }
}
console.log(f(1), f(2));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 4 a switch case inside a function cannot declare a class
function f(n: number): number { switch (n) { case 1: class A { v = 1; } return 1; default: return new A().v; } }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 4 a class returned by a function cannot be a mutable base
function make() { return class { a = 1; }; }
let Current = make();
class Z extends Current {}
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.

//# level 2 Refused for defining a class inside a function — a base class held by a parameter: `typeof X` holds no class but X, a constructor type any
class X { a = 1; }
function f(Base: typeof X): number { class Z extends Base {} return new Z().a; }
console.log(f(X));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 4 a function parameter cannot supply a base for a local class
class X { a = 1; }
function f(Base: new () => X): number { class Z extends Base {} return new Z().a; }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 4 an overload cannot admit arguments its implementation rejects
class C { v: string; constructor(a: number | string); constructor(a: string, b: string); constructor(a: string, b?: string) { this.v = a + (b ?? ""); } }
const F: new (a: number | string) => C = C;
class M { m(a: string): string; m(a: "x"): string { return a; } }
console.log(new F(2).v, new M().m('y'));
//! overload-implementation
//! overload-implementation

//# a function accepts a derived constructor for an inherited static field
class C { static n: number = 1; }
class D extends C {}
function f(k: typeof C): number { return k.n; }
console.log(f(D));
//= 1

//# level 2 Refused for choosing a base class at run time — class values, a class extends a variable that holds a class
class C { static readonly two = 2; three = 3; }
let K = C;
class D extends K {}
console.log(D.two, new D().three, new D() instanceof C);
//! Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.

//# level 2 Refused for defining a class inside a function — a class in a function has type parameters
function f(k: number): void {
  class Box<T> {
    static made = 0;
    readonly more: T[] = [];
    constructor(readonly value: T, readonly other?: T) { Box.made += k; }
    get(): T { return this.value; }
    map<U>(g: (x: T) => U): Box<U> { return new Box(g(this.value)); }
    pick(): T | number { return k > 5 ? this.value : k; }
    is(o: Box<T>): boolean { return o instanceof Box; }
  }
  class Named<T> extends Box<T> { constructor(readonly name: string, v: T) { super(v); } override get(): T { console.log(this.name); return super.get(); } }
  const b = new Box(3), s = new Box<string>("a", "b");
  console.log(b.get() + 1, s.get().length, s.other, b.map(x => "m" + x).get(), Box.made, b.pick(), s.pick());
  const n: Box<number> = new Named("nn", 7);
  console.log(n.get(), n instanceof Box, b.is(n));
}
f(2); f(10);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# a class in a function with type parameters is tested for only where the value's type says its type arguments
function f(x: unknown): boolean { class Box<T> { constructor(public v: T) {} } return x instanceof Box; }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class with type parameters that is made in a function, or by an expression, is a value of its own type
import { Cell, cells } from "Lib/lib.ts";
const V = class<X> { static made = 0; constructor(public b: X) {} get(): X { return this.b; } map<U>(f: (x: X) => U) { return new V(f(this.b)); } };
V.made++; console.log(new V("e").get(), new V(2).map(x => x + "!").get(), V.made, V);
function mk(n: number) { return class Box<T> { static count = 0; constructor(public v: T) { Box.count += n; } static of<U>(u: U) { return new Box(u); } }; }
const A = mk(1), B = mk(10); const a = new A("x"), b = new B(2), c = A.of([1]);
console.log(a.v, b.v, c.v.length, A.count, B.count, a instanceof A, A === B, A === A);
class D extends A<string> { twice() { return this.v + this.v; } }
const d = new D("q"); console.log(d.twice(), A.count, d instanceof A);
const held = { K: V }, list = [V]; const take = (k: typeof V) => new k(3).b;
console.log(new held.K(4).b, new list[0]!(7).b, take(V));
function f<T extends string | number>(t: T) { const P = class<U extends string | number> { constructor(public a: T, public u: U) {} text() { return `${this.a},${this.u}`; } }; const p = <W extends string | number>(w: W) => new P(t, w); return p(1).text() + p("v").text() + (p(t) instanceof P); }
console.log(f("s"), f(1)); console.log(cells(3), new Cell("w").t);
//@ Lib/lib.ts
export class Cell<T> { constructor(public t: T) {} }
export function cells(n: number): string { const C = class<T> { constructor(readonly t: T) {} both(): T[] { return [this.t, this.t]; } }; return new C(n).both().join() + new C("s").both().join(); }
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 4 a generic local class cannot supply an instantiated constructor
function f() { class Box<T> { constructor(public v: T) {} } const make: new (x: number) => Box<number> = Box; return new make(1).v; }
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class in a generic function: each call of the function makes a class at its type arguments
function make<T>(first: T, show: (x: T) => string) {
  let last: T = first;
  class Holder {
    static count = 0;
    static seen: T[] = [];
    value: T;
    constructor(v: T, readonly tag = "t") { this.value = v; last = v; Holder.count++; Holder.seen.push(v); }
    text(): string { return show(this.value) + this.tag + show(last) + Holder.count + Holder.seen.length; }
    swap(o: Holder): T { const t = o.value; o.value = this.value; return t; }
    static readonly k = 4;
  }
  const h = new Holder(first);
  console.log(h.text(), h instanceof Holder, Holder.k);
  return { Holder, get: () => last };
}
const a = make(1, x => "n" + x), b = make("s", x => x + "!"), c = make(5, x => "c" + x);
const A = a.Holder;
const x = new A(3), y = new b.Holder("q");
console.log(x.text(), y.text(), a.get(), b.get().length);
console.log(x instanceof A, x instanceof c.Holder, x.value + 1, y.value.length);
class Out extends A { constructor() { super(9, "out"); } more(): number { return this.value * 2; } }
console.log(new Out().more(), new Out().text(), new Out() instanceof A);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.

//# level 2 Refused for defining a class inside a function — a class in a method of a generic class, or a class expression, uses the type parameters around it
class Tree<K, V> {
  constructor(private readonly k: K, private v: V | undefined) {}
  cursor(): { next(): V | undefined; key(): K } {
    const outer = this;
    class Cursor { used = false; #n = 0; next(): V | undefined { this.#n++; if (this.used) return undefined; this.used = true; return outer.v; } key(): K { return outer.k; } same(o: Cursor): boolean { return o.#n === this.#n && #n in o; } }
    const c = new Cursor(); console.log(c.same(c), c instanceof Cursor);
    return c;
  }
  each<R>(f: (v: V, k: K) => R): R[] {
    class Acc { items: R[] = []; add(r: R | undefined): this { if (r !== undefined) this.items.push(r); return this; } }
    const a = new Acc();
    if (this.v !== undefined) a.add(f(this.v, this.k));
    return a.add(undefined).items;
  }
}
const t = new Tree("a", 5), u = new Tree(1, "x");
const c = t.cursor(); console.log(c.next(), c.next(), c.key());
const d = u.cursor(); console.log(d.next(), d.next(), d.key());
console.log(t.each((v, k) => k + v).join(), u.each((v, k) => k * 2).join());
interface Stack<T> { push(x: T): void; pop(): T | undefined; readonly size: number }
function stack<T>(...xs: T[]): Stack<T> {
  return new class implements Stack<T> { #xs = [...xs]; push(x: T) { this.#xs.push(x); } pop() { return this.#xs.pop(); } get size() { return this.#xs.length; } }();
}
const s = stack(1, 2); s.push(3); console.log(s.pop(), s.pop(), s.size); const e = stack<string>(); console.log(e.pop(), e.size);
function pair<A, B>(a: A, b: B) { class P<C> { constructor(readonly c: C, readonly a2 = a, readonly b2 = b) {} three(): [A, B, C] { return [this.a2, this.b2, this.c]; } } return new P(true).three(); }
console.log(pair(1, "z").join());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is '(Anonymous class)' and the destination is 'Stack<T>' at 'size'. Declare the accessor in the exposed type.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — classes in generic code: constraints, abstract classes, keys, values that may be absent
// own parameters, joins, statics, extends, constraint, hidden slots
interface Shape { area(): number }
class Outer<T extends Shape> {
  constructor(protected readonly items: T[]) {}
  biggest(): T | undefined {
    const items = this.items;
    class Best<M> { best: T | undefined; meta: M | undefined; constructor(readonly d: M) {} run(): T | undefined { for (const x of items) if (!this.best || x.area() > this.best.area()) this.best = x; return this.best; } }
    return new Best("q").run();
  }
}
class Sq implements Shape { constructor(readonly s: number) {} area(): number { return this.s * this.s; } }
console.log(new Outer([new Sq(2), new Sq(5), new Sq(3)]).biggest()?.s);
function group<K extends string | number, V extends string | number>(xs: V[], key: (v: V) => K) {
  abstract class Base { abstract size(): number; protected m = new Map<K, V[]>(); }
  class G extends Base { add(v: V): void { const k = key(v); const a = this.m.get(k); if (a) a.push(v); else this.m.set(k, [v]); } size(): number { return this.m.size; } entries(): [K, V[]][] { return [...this.m]; } }
  const g = new G(); for (const x of xs) g.add(x);
  const b: Base = g; console.log(b.size(), b instanceof G);
  return g.entries().map(([k, v]) => `${k}:${v.join("+")}`).join();
}
console.log(group([1, 2, 3, 4], x => x % 2), group(["a", "bb", "c"], x => x.length));
function maybe<T>(x: T | undefined): T | undefined { class M { v = x; get(): T | undefined { return this.v; } or(y: T): T { return this.v ?? y; } } const m = new M(); return m.get() === undefined ? undefined : m.or(m.v!); }
console.log(maybe(0), maybe<string>(undefined), maybe("k"), maybe<number>(undefined));
function run(): void {
  class Node1<T> { next: Node1<T> | undefined; constructor(public v: T) {} add(v: T): Node1<T> { const n = new Node1(v); n.next = this; return n; } }
  let n = new Node1(1).add(2).add(3); let s = ""; for (let p: Node1<number> | undefined = n; p; p = p.next) s += p.v; console.log(s);
}
run();
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — classes in generic code: inherited, nested, in arrow and async functions
function outer<T>(seed: T) {
  const Alias = class Named { static last: T | undefined; static readonly all: T[] = [seed]; constructor(public x: T) { Named.last = x; Named.all.push(x); } };
  class Sub extends Alias { static extra = Alias.all.length; constructor(x: T, public y = x) { super(x); } both(): T[] { return [this.x, this.y]; } inner() { const me = this; return class { v = me.x; w: T[] = me.both(); }; } }
  return Sub;
}
const N = outer(1), S2 = outer("s");
const n = new N(4), s = new S2("t", "u");
console.log(n.both().join(), s.both().join(), n instanceof N, new (n.inner())().w.length, new (s.inner())().v.length);
function counter<K extends string | number>() {
  return new class { #m = new Map<K, number>(); hit(k: K): number { const n = (this.#m.get(k) ?? 0) + 1; this.#m.set(k, n); return n; } }();
}
const ck = counter<string>(); ck.hit("a"); console.log(ck.hit("a"), ck.hit("b"), counter<number>().hit(1));
class Reg<T> {
  private readonly list: { run(): T }[] = [];
  add(x: T): void { class R { constructor(private readonly at: number) {} run(): T { return x; } } this.list.push(new R(1)); }
  all(): T[] { return this.list.map(r => r.run()); }
}
const r = new Reg<number>(); r.add(4); r.add(5); console.log(r.all().join());
async function later<T>(x: T): Promise<T> { class Q { async get(): Promise<T> { await Promise.resolve(); return x; } } return await new Q().get(); }
later(6).then(v => console.log("later", v + 1));
const arrow = <T>(x: T) => { class A { v = x; } return new A().v; };
console.log(arrow(3), arrow("z"));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Ignoring a promise without handling it is not in Caldril at level 2. Await the promise or use void to mark an intentional discard.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — the static fields of a class made in a generic function, from outside it
function f<T>(x: T) { class A { static v: T = x; static n = 1; static log: T[] = [x]; static { A.n++; } } return A; }
const A = f(1), B = f("b"); A.v = 7; A.n += 4; A.log.push(2); console.log(A.v + 1, B.v.length, A.n, B.n, A.log.length);
class D extends A { static own = 3; w = 1; } console.log(D.v, D.own, D["n"], new D().w);
abstract class Q<T> { abstract g(): T; }
function mk<T>(x: T): Q<T> { return new class extends Q<T> { g(): T { return x; } }(); }
console.log(mk(4).g(), mk("s").g());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class in generic code has a static method
function f<T>(x: T) { class A { static v: T = x; static m(): T { return A.v; } } return A.m(); }
console.log(f(1));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# a class in a static member of a generic class is not built yet
class Box<T> { static make(): number { class L { a = 1; } return new L().a; } }
console.log(Box.make());
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 4 a recursive function cannot manufacture a class in its body
function rec<T>(x: T, d: number): string { class Z { v = x; } const z = new Z(); return d === 0 ? String(z instanceof Z) : rec([x], d - 1); }
console.log(rec(1, 2));
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class in a function uses the private and protected members of the class around it
class Tree {
  private v = 5;
  constructor(protected w: number) {}
  read(): number { const outer = this; class Cursor { next(): number { return outer.v + outer.w; } } return new Cursor().next(); }
}
console.log(new Tree(2).read());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# a generic class can be used as a value where a construct signature type says what it makes
abstract class Part { abstract text(): string; }
class Leaf<T> extends Part { constructor(readonly value: T, readonly tag = "t") { super(); } text(): string { return `${this.tag} ${typeof this.value}`; } }
class Many<T> { readonly all: T[]; constructor(first: T, ...rest: T[]) { this.all = [first, ...rest]; } }
function make<T>(c: new (x: T) => Leaf<T>, x: T): Leaf<T> { return new c(x); }
function build<A, C>(c: new (a: A) => C, a: A): C { return new c(a); }
console.log(make(Leaf, 3).text(), make(Leaf, "a").value, make<boolean>(Leaf, true).value);
console.log(build<number, Many<number>>(Many, 1).all.length);
const parts: (new (v: number) => Part)[] = [Leaf];
console.log(new parts[0](1).text());
const named = new Map<string, new (n: number) => { readonly value: number }>([["leaf", Leaf]]);
const found = named.get("leaf");
if (found !== undefined) console.log(new found(7).value);
const m: new (first: number, ...xs: number[]) => Many<number> = Many;
console.log(new m(1, 2, 3).all.length);
const held: { ctor: new (n: number) => Leaf<number> } = { ctor: Leaf };
const leaf: unknown = new Leaf("x");
console.log(new held.ctor(5).value, leaf instanceof held.ctor);
//= t number a true
//= 1
//= t number
//= 7
//= 3
//= 5 true

//# an alias of a generic class preserves its constructor
class Box<T> { constructor(readonly v: T) {} }
let b = Box;
console.log(new b(2).v, new b("v").v);
//= 2 v

//# a generic function can specialize a constructor through an alias
class Box<T> { constructor(readonly v: T) {} }
function f<T>(x: T): Box<T> { const c: new (v: T) => Box<T> = Box; return new c(x); }
console.log(f(1).v);
//= 1

//# level 2 Refused for defining a class inside a function — the static blocks of a class in a function run each time its declaration is reached, in order with its fields, also where it has no static field
const told: string[] = [];
const tell = (text: string): void => { told.push(text); };
function declares(n: number): void {
    class A { static { tell(`A${n}`); } }
    class B extends A { static { tell(new B() instanceof A ? "B" : ""); } static { tell("B2"); } }
    class C { static { tell("first"); } static x = n + 1; static { tell(`x${C.x}`); } static y = C.x * 2; static { tell(`y${C.y}`); } }
    const D = class { static { tell("D"); } v = n; };
    tell(`${new B() instanceof A} ${new C() instanceof C} ${new D().v}`);
}
declares(1); declares(2);
for (let at = 0; at < 2; at++) { class L { static { tell(`L${at}`); } } tell(`${new L() instanceof L}`); }
const make = <T>(value: T): T => { class G { static { tell("G"); } constructor(readonly held: T) {} } return new G(value).held; };
tell(make("g"));
console.log(told.join(" "));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class in a function uses a function and a class that a constant of the module holds
class Kept { v = 1; }
const Named = Kept;
const twice = (text: string): string => text + text;
function uses(): string { class A { x = twice("a"); y: string; constructor() { this.y = twice("b"); } z() { return twice("c") + new Named().v; } } const a = new A(); return a.x + a.y + a.z(); }
console.log(uses());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — a class in a function with type parameters and a static method
function holds(): number { class A<T> { static made(): number { return 1; } constructor(readonly v: T) {} } return A.made() + new A(1).v; }
console.log(holds());
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 3 a class expression that extends an instance of a generic class, as an entry of a dictionary of construct signatures
class Box<T> { constructor(public v: T) {} }
const boxes: Record<string, new (v: string) => Box<string>> = { b: class extends Box<string> { constructor(v: string) { super(v + "b"); } } };
console.log(Object.keys(boxes).length, new boxes.b!("q").v);
//= 1 qb

//# level 3 classes in a dictionary and a Map, at a type of their own objects
interface I { a(): number }
class A implements I { n = 1; a(): number { return 3; } }
class B extends A { m = 2; }
const d: Record<string, new (x: number) => A> = { A, b: B };
const i: Record<string, (new () => I) | undefined> = { a: A };
const m = new Map<string, new () => A>([["a", A], ["b", B]]);
console.log(new d.A!(1).n, new d.b!(1) instanceof B, new i.a!().a(), new (m.get("b")!)().n);
//= 1 true 3 1

//# level 3 a class in a dictionary whose objects are read as another type
class A { n = 1; }
const d: Record<string, new () => { n: number }> = { a: A };
console.log(new d.a!().n, new d.a!() instanceof A);
//= 1 true

//# level 4 a constructor selected from a dictionary needs a presence check
const d: Record<string, new (m: string) => Error> = { t: TypeError };
console.log(new d.t!("x").message);
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 3 a class in the entries of a Map whose objects are read as another type
class A { n = 1; }
const m = new Map<string, new () => { n: number }>([["a", A]]);
console.log(new (m.get("a")!)().n);
//= 1

//# level 2 Refused for defining a class inside a function — A local class reads a parameter property by a pattern with another name
class V { constructor(public a: number, readonly b: string) {} }
function run(a: number): number {
  const v = new V(a + 1, "t");
  class C { m(o: V): number { const { a: got, b: t } = o; return got + t.length + a; } }
  return new C().m(v);
}
console.log(run(3));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 4 a constructor stored for a different class must construct that class
class Dog { name = "d"; }
class Cat { name = "c"; }
const list = [Dog, Cat];
const one = [Dog];
one.push(Cat);
const map = new Map([["d", Dog], ["c", Cat]]);
for (const k of [...[Dog], ...[Cat]]) console.log(new k().name);
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'Cat' and the destination is 'Dog'. Construct an object with the declared fields.
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'Cat' and the destination is 'Dog'. Construct an object with the declared fields.

//# joining classes with identical members preserves both constructors
class Dog { name = "d"; }
class Cat { name = "c"; }
for (const k of [...[Dog], ...[Cat]]) console.log(new k().name);
//= d
//= c

//# a class of a list is passed to a function that takes a construct signature
class Dog { name = "d"; }
class Cat { name = "c"; }
const f = (k: new () => { name: string }): string => new k().name;
console.log([Dog].map((k: new () => { name: string }) => new k().name).join(), [Dog, Dog].map(f).join(), f(Cat));
//= d d,d c

//# functions that make the objects of two classes, in one list
class Dog { name = "d"; }
class Cat { name = "c"; }
const makers: (() => { name: string })[] = [() => new Dog(), () => new Cat()];
const make = (k: () => { name: string }): string => k().name;
console.log(makers.map(make).join(), [Dog, Dog].map(k => new k().name).join());
//= d,c d,d

//# a class that is held at several constructor types is one value
interface Named { readonly name: string }
class Cat { readonly name = "c"; constructor(readonly age: number) {} }
class Many { readonly name = "m"; constructor(readonly age: number, readonly more = 2) {} }
class Two { readonly name: string; constructor(a: number); constructor(a: string, b: number); constructor(a: number | string, b?: number) { this.name = `${a}${b ?? ""}`; } }
type Kind = new (age: number) => Named;
const cat: Kind = Cat, all: Kind[] = [Cat, Many, Two], wide: new (age: number) => { readonly name: string; readonly age: number } = Cat;
const two: new (a: string, b: number) => Two = Two;
function isCat(kind: Kind): boolean { return kind === Cat; }
console.log(cat === Cat, all[0] === Cat, all[1] === Many, all[1] === Cat, wide === Cat, isCat(Cat), isCat(Many), all.indexOf(Many));
console.log(new Cat(1) instanceof cat, new Many(1) instanceof all[1]!, new Two("a", 1) instanceof two, new Cat(1) instanceof all[1]!, new all[2]!(4).name, new two("b", 2).name);
//= true true true false true true false 1
//= true true true false 4 b2

//# a class used at a construct signature type that makes an interface is the class itself
interface Named { n: string } type Maker = new () => Named;
class A { n = "a"; } class B { n = "b"; } class D extends A { m = 1; }
const own = A; const c: Maker = A; const d: Maker = own; const l: Maker[] = [A, B, A]; const r: Record<string, Maker> = { a: A, d: D };
const is = (k: Maker) => k === A; const wide: new () => { readonly n: string } = A;
console.log(c === A, d === own, d === A, wide === A, wide === c, l[0] === A, l[1] === A, l[1] === B, l[0] === l[2]);
console.log(is(A), is(B), is(D), r["a"] === A, r["d"] === A, r["d"] === D, c !== A, l.indexOf(B));
console.log(new c().n, new l[1]!().n, new c() instanceof A);
//= true true true true true true false true true
//= true false false true false true false 1
//= a b true

//# A class with several constructors is a value of its own where no construct signature is expected
class P { readonly t: string; constructor(x: number, y: number); constructor(t: string); constructor(a: number | string, y?: number) { this.t = y === undefined ? `${a}` : `${a},${y}`; } }
class Q extends P { constructor() { super("q"); } }
let kind = P; const c2: new (x: number, y: number) => P = kind; console.log(new c2(3, 4).t);
const x: unknown = new Q(); console.log(x instanceof kind, ({}) instanceof kind, kind === P, kind);
const s = new Set([P]); console.log(s.has(kind)); function pick(b: boolean): typeof P { return b ? kind : P; } console.log(new (pick(true))("z").t, new (pick(false))(5, 6).t);
const m = new Map<string, typeof P>([["p", P]]); const K = m.get("p"); if (K) console.log(new K("map").t);
class R { constructor(...n: number[]); constructor(s: string); constructor(...a: (number | string)[]) { console.log(a.length); } } let r = R; new r(1, 2, 3); new r("s");
//= 3,4
//= true false true [class P]
//= true
//= z 5,6
//= map
//= 3
//= 1

//# level 2 Refused for defining a class inside a function — Such a value in a parameter, as a base class, and one of an abstract class
class P { readonly t: string; constructor(x: number, y: number); constructor(t: string); constructor(a: number | string, y?: number) { this.t = y === undefined ? `${a}` : `${a},${y}`; } }
class S0 { static z = 3; constructor(a: number); constructor(a: string, b: number); constructor(a: number | string, b?: number) { console.log(a, b); } } let sk = S0; console.log(sk.z, new sk("a", 1));
abstract class AB { constructor(a: number); constructor(a: string); constructor(a: number | string) {} } let ab = AB; console.log(ab === AB);
function mix(B: typeof P): string { class M extends B { constructor() { super("m"); } } return new M().t; } console.log(mix(P));
const get = (): typeof P => { console.log("got"); return P; }; console.log(new (get())("v").t);
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# an alias of an overloaded class accepts a matching constructor signature
class P { constructor(x: number, y: number); constructor(t: string); constructor(a: number | string, y?: number) {} }
let kind = P; const c: new (x: string) => P = kind;
console.log(new c("ok") instanceof P);
//= true

//# level 2 Refused for defining a class inside a function — A class in a block uses a variable that is declared after it there
function a(): string {
  class G { greet(n: string): string { return `${greeting} ${n} ${count}`; } static hi(): string { return greeting; } }
  function mk(): G { return new G(); }
  let greeting = "hello"; const count = 3;
  const g = mk(); greeting = "bye"; return g.greet("Ann") + G.hi();
}
console.log(a());
function b<T>(t: T): T[] { class H { get(): T[] { return [held]; } } const held = t; return new H().get(); }
console.log(b(5));
const fs: (() => number)[] = [];
for (const i of [1, 2]) { class L { n(): number { return k; } } const k = i * 10; fs.push(() => new L().n()); }
console.log(fs.map(f => f()));
function c(): number { class M { x = later; } class N extends M { y = this.x + 1; } const later = 4; return new N().y; }
console.log(c());
function d(x: number): string { switch (x) { case 1: { class Q { s() { return o.v; } } const o = { v: "o" }; return new Q().s(); } default: return "-"; } }
console.log(d(1));
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# alone the values that a class has at several types are one value for `===`
interface Named { readonly name: string }
class Cat { readonly name = "c"; constructor(readonly age: number) {} }
class Box<T> { constructor(readonly v?: T) {} }
class Opt { constructor(readonly a = 1, readonly b = 2) {} sum() { return this.a + this.b; } }
const one: new (age: number) => Named = Cat, all: (new (age: number) => Named)[] = [Cat];
const n: new (x: number) => Box<number> = Box, t: new (x: string) => Box<string> = Box, u: new (x: number) => object = Box;
const o0: new () => Opt = Opt, o1: new (a: number) => { sum(): number } = Opt;
console.log(one === Cat, Cat === one, all[0] === one, all[0] === Cat, n as unknown === t, n as unknown === u);
console.log(o0 === Opt, o1 === Opt, o0 as unknown === o1, new o0().sum(), new o1(5).sum(), new o0() instanceof o1);
//= true true true true true true
//= true true true 3 7 true

//# an error class of the library is no value, and one that extends it is
const E = TypeError;
class A extends E {}
console.log(new E("m") instanceof E, new A("x") instanceof TypeError, [A].map(k => new k("y").message).join());
//= true true y

//# library error constructors can be held by arrays and records
const list = [TypeError, TypeError];
const held = { E: RangeError };
function make(k: typeof Error): string { return new k("m").message; }
console.log(list.at(0) === TypeError, make(held.E), make(Error));
//= true m m

//# a class where an object with its static members is wanted
interface Sided { sides: number }
class C { static sides = 1; }
class D { static sides = 2; d = 1; }
const one: Sided = C;
const m = new Map<string, Sided>([["c", C]]), r: Record<string, Sided> = { C };
function f(k: typeof C | typeof D): Sided { return k; }
f(D);
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'typeof C' and the destination is 'Sided'. Construct an object with the declared fields.
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'typeof C' and the destination is 'Sided'. Construct an object with the declared fields.
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'typeof C' and the destination is 'Sided'. Construct an object with the declared fields.
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'typeof C | typeof D' and the destination is 'Sided'. Construct an object with the declared fields.

//# a class held at a construct signature of an interface is the same value there
class Dog { name = "d"; }
class Cat { name = "c"; #x = 1; get x() { return this.#x; } }
console.log([Dog].map((k: new () => { name: string }) => new k().name).join());
function show(k: new () => { name: string }): string { const o = new k(); o.name += "!"; return `${o.name}${k === Cat}`; }
console.log(show(Cat), show(Dog));
const k: new () => { readonly name: string } = Cat;
const m = new Map<new () => { readonly name: string }, number>([[k, 1]]);
console.log(k === Cat, m.get(Cat), new Set([k, Cat]).size, [k].includes(Cat), [k].indexOf(Cat));
//= d
//= c!true d!false
//= true 1 1 true 0

//# level 2 Refused for defining a class inside a function — The initializer of a field of a class in a function reads a variable that is assigned after the class
function f(): void { let x: number; class L { v: number = x; } x = 1; console.log(new L().v); const M = class { w = x + 1; }; x = 6; console.log(new M().w, new L().v); } f();
function g(): void { let y: string; class K { a = y; s(): string { return y; } } y = "q"; const k = new K(); y = "r"; console.log(k.a, k.s()); } g();
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.

//# level 2 Refused for defining a class inside a function — and stops where the class is made into an object before that
function f(): void { let x: number; class L { v: number = x; } console.log(new L().v); x = 1; } f();
//! Defining a class inside a function is not in Caldril at level 2. Move the class declaration to module scope.
