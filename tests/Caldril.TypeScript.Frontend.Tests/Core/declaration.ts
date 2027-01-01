//# alone Overriding Error.cause cannot admit an incompatible aliased write
// spec: CMP-HIL-006(12)
class E extends Error { override cause: string = "a"; }
const e = new E(); const base: Error = e; base.cause = 42; console.log(e.cause);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'E' and the destination is 'Error' at 'cause'. Write through the original type or make a separate copy.

//# alone Declaring a narrower Error.cause cannot make an unchecked write safe
class E extends Error { declare cause: string; }
const e = new E(); const base: Error = e; base.cause = 42; console.log(e.cause);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'E' and the destination is 'Error' at 'cause'. Write through the original type or make a separate copy.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A parameter property cannot widen Error.cause through a shared reference
class E extends Error { constructor(override cause: string) { super("x"); } }
const e = new E("a"); const base: Error = e; base.cause = 42; console.log(e.cause);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'E' and the destination is 'Error' at 'cause'. Write through the original type or make a separate copy.

//# alone A block can initialize the receiver after local setup
class A { x: number = 1; } class B extends A { constructor() { const n = 1; { super(); } console.log(n); } }
console.log(new B().x);
//= 1
//= 1

//# alone A constructor cannot initialize its receiver twice
// spec: CMP-HIL-007(5)
class A { x: number = 1; } class B extends A { constructor() { super(); super(); } }
new B();
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# alone A loop cannot repeatedly initialize its derived receiver
class A { x: number = 1; } class B extends A { constructor() { super(); for (let n = 0; n < 2; n++) { super(); } } }
new B();
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# alone A nested expression cannot initialize the receiver a second time
class A { x: number = 1; } class B extends A { constructor() { super(); const y = [super()]; } }
new B();
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# alone Both branches initialize the receiver
// spec: CMP-HIL-007(5)
class A { x: number = 1; } class B extends A { constructor(b: boolean) { if (b) { super(); } else { super(); } } }
console.log(new B(true).x, new B(false).x);
//= 1 1

//# alone A derived constructor cannot skip receiver initialization
class A { x = 1; } class B extends A { constructor(b: boolean) { if (b) super(); } }
new B(false);
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# alone A throwing branch does not produce an uninitialized instance
class A { x = 1; } class B extends A { constructor(b: boolean) { if (b) super(); else throw new Error(); } }
console.log(new B(true).x);
//= 1

//# alone A handler cannot silently skip a failed base constructor
class A { x = 1; } class B extends A { constructor() { try { super(); } catch {} } }
new B();
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# alone A generic derived constructor requires a single direct super call
class A { x: number = 1; } class B<T> extends A { constructor(b: boolean) { if (b) { super(); } else { super(); } } }
console.log(new B(true).x, new B(false).x);
//! = Caldril cannot yet compile this base constructor call. Call super(...) once directly in the constructor body.

//# alone A super call in a nested function cannot initialize the constructor
class A { x: number = 1; } class B extends A { constructor() { const f = () => { super(); }; f(); } }
//! TS2377
//! TS2337

//# alone A generic base constructor initializes the subclass
class A<T> { constructor(readonly x: T) {} } class B extends A<number> { constructor() { console.log(1); { super(1); } } }
console.log(new B().x);
//= 1
//= 1

//# alone A linked base constructor initializes the subclass
import { A } from "L/a.ts"; class B extends A { constructor() { console.log(1); { super(); } } }
console.log(new B().x);
//@ L/a.ts
export class A { x: number = 1; }
//= 1
//= 1

//# alone An indexed method read needs a presence check
const k: string = "a" + 1; class A { [k](): number { return 1; } }
console.log(new A()[k]());
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# alone A computed method uses its evaluated key
const k: string = "a" + 1; class A { [k](): number { return 1; } }
const a = new A(); if (k in a) console.log(a[k]());
//= 1

//# alone A computed field name must have a literal or unique symbol type
function f(): "a" { return "a"; } class A { [f()]: number = 1; }
//! TS1166

//# alone A type-only field creates no own member
class A { declare x: number; }
console.log(Object.hasOwn(new A(), "x"));
//= false

//# alone A required read cannot rely on a type-only field
class A { declare x: number; }
console.log(new A().x);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A narrowed inherited declaration cannot make a writable field unsound
class A { x: number | string = 1; } class B extends A { declare x: number; }
const b = new B(), a: A = b; a.x = "bad"; console.log(b.x);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'B' and the destination is 'A' at 'x'. Write through the original type or make a separate copy.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A declaration alone does not initialize a static field
class A { x: number = 1; } class B extends A { declare static x: number; }
console.log(B.x);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone An untyped field declaration does not establish a value
class A { x: number = 1; } class B extends A { declare x; }
console.log(new B().x);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone An instance method cannot use declare
class A { declare m(): void; }
//! TS1031

//# alone A static method cannot use declare
class A { static declare m(): void; }
//! TS1031

//# alone A field cannot use export
class A { export x: number = 1; }
//! TS1031

//# alone A method cannot be static and abstract
class A { static abstract x: number; }
//! TS1253

//# alone A field that shadows a base method controls dynamic dispatch
class A { m(): number { return 1; } } class B extends A { override m = (): number => 2; }
const a: A = new B(); console.log(a.m());
//= 2

//# alone A field cannot override an accessor
class A { get m(): number { return 1; } } class B extends A { override m: number = 2; }
//! TS2610

//# alone An instance method cannot be replaced
class A { m(): number { return 1; } } const a = new A(); a.m = (): number => 2;
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# alone An interface method cannot be replaced
interface I { m(): number; } function f(i: I): void { i.m = (): number => 2; }
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# alone A pattern cannot replace a method
class A { m(): number { return 1; } } const a = new A(); [a.m] = [(): number => 2];
//! Replacing a method at run time is not in Caldril at level 4. Pass the replacement as a callback.

//# alone An object literal cannot initialize a class variable
class A { x: number = 1; } const a: A = { x: 1 };
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'A'. Construct an instance with new.

//# alone A class parameter requires a class instance
class A { x: number = 1; } function f(a: A): void {} f({ x: 1 });
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'A'. Construct an instance with new.

//# alone A satisfies check leaves a structural value unchanged
class A { x: number = 1; } const a = { x: 1 } satisfies A;
console.log(a.x, a instanceof A);
//= 1 false

//# alone An assertion cannot give a literal class identity
class A { x: number = 1; } const a = { x: 1 } as A;
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'A'. Construct an instance with new.

//# alone A static write through a subclass shadows the inherited property
class A { static n: number = 1; } class B extends A {} B.n = 2;
console.log(A.n, B.n);
//= 1 2

//# alone A static update through this shadows the inherited property
class A { static n: number = 1; } class B extends A { static m(): void { this.n++; } }
B.m(); console.log(A.n, B.n);
//= 1 2

//# alone An assignment pattern can shadow an inherited static field
class A { static n: number = 1; } class B extends A {} [B.n] = [2];
console.log(A.n, B.n);
//= 1 2

//# alone Static method and initializer retain the constructor
class A { static m(): void { const c = this; console.log(c === A); } static n: typeof A = this; }
A.m(); console.log(A.n === A);
//= true
//= true

//# alone A static block can use its constructor value
class A { static x: number = 1; static { console.log(this === A); } }
//= true

//# alone The imported subclass owns a shadowing static property
import { A, B } from "L/a.ts"; B.n = 2;
console.log(A.n, B.n);
//@ L/a.ts
export class A { static n: number = 1; }
export class B extends A {}
//= 1 2

//# alone A local subclass shadows a linked static property
import { A } from "L/a.ts"; class B extends A {} B.n = 2;
console.log(A.n, B.n);
//@ L/a.ts
export class A { static n: number = 1; }
//= 1 2

//# alone A stored source namespace keeps its exports
namespace N { export const x: number = 1; } const n = N;
console.log(n.x);
//= 1

//# alone A stored namespace keeps a promise export
import * as a from "./a.ts"; const v = a;
console.log(v.x, await v.p);
//@ a.ts
export const x: number = 1; export const p = Promise.resolve(1);
//= 1 1

//# alone A stored linked namespace keeps its exports
import * as a from "L/a.ts"; export function v(): object { return a; }
console.log("x" in v());
//@ L/a.ts
export const x: number = 1;
//= true

//# alone A dependency completes its asynchronous loop before entry
import { x } from "./a.ts"; console.log(x);
//@ a.ts
export const x: number = 1; for await (const n of [1]) { console.log(n); }
//= 1
//= 1

//# alone A static block cannot await an iterator
class A { static { for await (const n of [1]) { console.log(n); } } }
//! TS18038

//# alone A namespace initializer cannot await an iterator
namespace N { for await (const n of [1]) { console.log(n); } export const x: number = 1; } console.log(N.x);
//! TS1103

//# alone A class declaration cannot be async
async class A {}
//! TS1042

//# alone An ambient class has no runtime binding
declare class A { x: number; }
console.log(typeof A);
//! Using unbound 'A' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# alone An ambient enum has no runtime binding
declare enum E { A }
console.log(typeof E);
//! = Caldril cannot yet compile `E`. Split the expression into explicitly typed local variables and perform each operation separately.

//# alone An ambient generic function has no runtime binding
declare function f<T>(x: T): T;
console.log(typeof f);
//! Using unbound 'f' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# alone An ambient overload family has no runtime binding
declare function f(x: string): void; declare function f(x: number): void;
console.log(typeof f);
//! Using unbound 'f' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# alone A free function cannot be abstract
abstract function f<T>(x: T): T { return x; }
//! TS1242

//# alone An overload implementation cannot introduce abstract
function f(x: string): void; function f(x: number): void; abstract function f(x: string | number): void {}
//! TS2512
//! TS2512
//! TS1242

//# alone An ordinary function cannot replace a constructor in instanceof
function g(): void {} console.log({} instanceof g);
//! instanceof-right-operand

//# alone A chain of type-only aliases remains erased in a linked consumer
import * as all from "Lib/names.ts";
console.log(all.n, "AA" in all);
//@ Lib/names.ts
export { A as AA } from "./alias.ts"; export const n = 1;
//@ Lib/alias.ts
export type { A } from "./types.ts";
//@ Lib/types.ts
export class A {}
//= 1 false

//# alone A type-only import cannot add a runtime export
// spec: CMP-SOURCE-005(8)
import * as a from "./a.ts"; const v = a;
console.log("A" in v);
//@ a.ts
import type { A } from "./b.ts"; export { A };
//@ b.ts
export class A {}
//= false

//# alone A type-only re-export cannot order an effectful file
// spec: CMP-SOURCE-005(8)
import * as a from "./a.ts";
console.log("A" in a);
//@ a.ts
import type { A } from "./b.ts"; export { A };
//@ b.ts
export class A {}
console.log("unexpected value dependency");
//! unreached-effectful-file

//# alone A type-only specifier cannot add a runtime export
import * as a from "./a.ts"; const v = a;
console.log("A" in v);
//@ a.ts
import { type A } from "./b.ts"; export { A };
//@ b.ts
export class A {}
//= false

//# alone A re-export of a type leaves other exports accessible
import * as a from "./a.ts"; const v = a; console.log(v.y);
console.log("A" in v);
//@ a.ts
export type { A } from "./b.ts"; export const y: number = 1;
//@ b.ts
export class A {}
//= 1
//= false

//# alone A stored closure cannot depend on a possibly uninitialized capture
function f(): void { let x: number; const g = (): number => x ?? 0; x = 1; console.log(g()); }
f();
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A call before assignment cannot use an unset capture
function f(): void { let x: number; function g(): number { return x ?? 0; } console.log(g()); x = 1; }
f();
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A block closure cannot rely on an uninitialized outer binding
{ let x: number; const g = (): number => x ?? 0; x = 1; console.log(g()); }
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone An object method cannot rely on an uninitialized outer binding
function f(): void { let x: number; const o = { m(): number { return x ?? 0; } }; x = 1; console.log(o.m()); }
f();
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A switch closure cannot rely on an uninitialized capture
switch (1 as number) { case 1: let x: number; const g = (): number => x ?? 0; x = 1; console.log(g()); }
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A function cannot rely on a module binding without an initializer
let x: number; function f(): number { return x ?? 0; } x = 1; console.log(f());
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone An initializer cannot read an unset capture in a function-local class
function f(): void { let x: number; class L { v: number = x ?? 0; } x = 1; console.log(new L().v); }
f();
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A method of a block-local class cannot rely on an unset capture
{ let x: number; class L { m(): number { return x ?? 0; } } x = 1; console.log(new L().m()); }
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A local class cannot be constructed before its declaration
function f(): number { const r = new L().v; class L { v: number = 1; } return r; }
//! TS2449

//# alone A class declared inside a function cannot capture a later local
function f(): void { class L { m(): number { return x; } } const l = new L(); const x: number = 1; console.log(l.m()); }
f();
//! Defining a class inside a function is not in Caldril at level 4. Move the class declaration to module scope.

//# alone A block-local class reads its captured value at the call
{ class L { m(): number { return x; } } const l = new L(); const x: number = 1; console.log(l.m()); }
//= 1

//# alone A function called before its captured declaration traps at the read
function f(): void { console.log(g()); const x: number = 1; function g(): number { return x; } }
f();
//^ trap NullDeref: main.ts:1:84: FirstValue before declaration of x

//# alone A block function called too early traps at the read
{ console.log(g()); const x: number = 1; function g(): number { return x; } }
//^ trap NullDeref: main.ts:1:72: 'x' is read before its declaration has run (FirstValue)

//# alone A switch function called too early traps at the read
switch (1 as number) { case 1: console.log(g()); const x: number = 1; function g(): number { return x; } }
//^ trap NullDeref: main.ts:1:101: 'x' is read before its declaration has run (FirstValue)

//# alone A static declaration needs initialization before a required read
class A { static x: number; } console.log(A.x);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A readonly static declaration needs initialization before a required read
class A { static readonly x: number; }
console.log(A.x);
//! Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.

//# alone A local symbol keeps its declared identity
const t: symbol = Symbol("t");
console.log(t === t);
//= true

//# alone A namespace cannot carry a provision token as data
// spec: CMP-TOKEN-002(2)
import * as a from "./a.ts"; const q = a.Parts;
//@ a.ts
export interface Part { size: number; } export const Parts: Provision<Part> = Symbol("parts"); export class A implements Part { size: number = 1; }
//! provision-token-use

//# alone A property callback must accept every argument of its interface
interface I { f: (x: number | string) => void; } const i: I = { f(x: number): void {} };
//! TS2322

//# alone An assertion cannot convert an unrelated class union
class A {} class B {} function f(x: A | number): B { return x as B; }
//! Using an object whose members cannot be verified against the requested type is not in Caldril at level 4. The source type is 'number | A' and the destination is 'B'. Construct an object with the declared fields.

//# alone An assertion cannot narrow an instance to an arbitrary subclass
class A {} function f<T extends A>(x: A): T { return x as T; }
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.

//# alone An assertion cannot narrow a number to an arbitrary type parameter
function f<T extends number>(x: number): T { return x as T; }
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# alone A keyed write cannot use an unchecked never assertion
class A { x: number = 1; m(): number { return 1; } } function f(a: A, k: "x" | "m"): void { a[k] = 1 as never; }
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# alone A computed key cannot write a getter
class A { get x(): number { return 1; } } function f(a: A, k: "x"): void { a[k] = 1; }
//! TS2540

//# alone A union of writable Error fields selects the requested slot
const e = new Error("x"); function f(k: "name" | "message"): void { e[k] = "z"; }
f("name"); f("message"); console.log(e.name, e.message);
//= z z

//# alone A fixed map key selects the size getter
const m = new Map<string, number>(); console.log(m["size"]);
//= 0

//# alone A computed collection property cannot read from the entry table
const m = new Map<string, number>(); function f(k: "size" | "get"): void { console.log(typeof m[k]); } f("size");
f("get");
//! = Caldril cannot yet compile a computed property of a collection. Select the property by its name or use the collection's entry methods.

//# alone A dictionary can store a member named size
const m: Record<string, number> = { size: 5 };
function f(k: string): void { console.log(m[k] ?? 0); } f("size");
//= 5

//# alone An imported class does not make unchecked keyed writes safe
import { A } from "L/a.ts"; function f(a: A, k: "x" | "m"): void { a[k] = 1 as never; }
//@ L/a.ts
export class A { x: number = 1; m(): number { return 1; } }
//! Asserting a primitive type without a check is not in Caldril at level 4. Check the primitive with typeof first.

//# alone An unknown exception cannot be destructured as an array
try { console.log(1); } catch ([a]) { console.log(2); }
//! TS2488

//# alone An unknown exception has no guaranteed message field
try { console.log(1); } catch ({ message }) { console.log(2); }
//! TS2339

//# alone An ambient constant has no runtime binding
declare const x: number;
console.log(typeof x);
//! Using unbound 'x' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# alone An ambient function has no runtime binding
declare function f(x: number): number;
console.log(typeof f);
//! Using unbound 'f' is not in Caldril at level 4. Supply an implementation or import a declared binding.

//# alone A provider registered through a const alias keeps the exported class identity
// spec: CMP-TOKEN-004(2)
import { Named, n } from "Catalog/parts.ts";
console.log(n(), providers(Named).count());
for (const provider of providers(Named)) console.log(provider.key().typeName(), provider.create().size);
//@ Catalog/parts.ts
export interface Part { size: number; } export const Parts: Provision<Part> = Symbol("parts"); export class A implements Part { size: number = 1; }
const B = A; provide(Parts, B); export default Parts; export { Parts as Named }; export function n(): number { return 1; }
//= 1 1
//= parts.ts/A 1
