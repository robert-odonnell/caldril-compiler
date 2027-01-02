//# a value of an unconstrained type parameter compared with a literal
function kind<T>(x: T): string { return x === "a" ? "a" : 1 === x ? "one" : x === true ? "true" : x === 2n ? "2n" : x !== -1 ? "other" : "minus"; }
console.log(kind("a"), kind(1), kind(true), kind(2n), kind("b"), kind(NaN), kind(null), kind(undefined), kind({}), kind(-1));
function pick<T>(x: T): number { switch (x) { case "a": return 1; case 0: return 2; default: return 3; } } console.log(pick("a"), pick(-0), pick([0]));
//= a one true 2n other other other other other minus
//= 1 2 3

//# a value of a type parameter is compared with a literal, and with a value of another type
class Box<T> {
  constructor(private readonly held: T) {}
  isOne(): boolean { return this.held === 1; }
  name(): string { switch (this.held) { case 1: return "one"; case "a": return "letter"; case null: return "null"; case undefined: return "undefined"; default: return "other"; } }
}
console.log([new Box(1), new Box("1"), new Box(true), new Box(null)].map(b => b.isOne()).join());
console.log(new Box(1).name(), new Box("a").name(), new Box(null).name(), new Box(undefined).name(), new Box(NaN).name());
function isBlank<T>(x: T): boolean { return x === "" || x === 0 || false === x || x === undefined || x === null; }
console.log([isBlank(""), isBlank(0), isBlank(-0), isBlank(false), isBlank(null)].join(), [isBlank("a"), isBlank(NaN), isBlank(true), isBlank({})].join());
function among<T>(xs: T[], x: T | string): number { let n = 0; for (const y of xs) if (y === x) n++; return n; }
console.log(among(["a", "b", "a"], "a"), among([1, 2], "a"), among<number | string>([1, "a"], "a"));
function same<T, U extends T>(x: T, y: U): boolean { return x === y; }
const o = { k: 1 };
console.log(same(1, 1), same<number | string, string>("a", "a"), same(o, o), same(o, { k: 1 }), same(NaN, NaN));
function big<T>(x: T): boolean { return x !== 5n; }
console.log(big(5n), big(5), big(6n));
//= true,false,false,false
//= one letter null undefined other
//= true,true,true,true,true false,false,false,false
//= 2 0 1
//= true true true false false
//= false true true

//# level 4 A property may declare several generic call signatures
interface Api { pass: { <T>(x: T): T; <T>(x: T, y: string): T }; }
function f(a: Api): number { return a.pass(1); }
console.log(typeof f);
//= function

//# level 3 constraints and local generics, an overload infers the implementations own binders
function first<X>(x: X): X;
function first<X, Y>(x: X, y: Y): X;
function first<A, B>(x: A, y?: B): A { return x; }
console.log("first", first<string>("a"), first(42, false));
//= first a 42

//# constraints and local generics, each union arm supplies the slot of a forwarded class constraint
type EventValue = { readonly type: "write"; value: number } | { readonly type: "end"; code: string };
function tag<E extends { readonly type: string }>(event: E): string { return event.type; }
class Reader<E extends { readonly type: string }> {
  readonly event: E;
  constructor(event: E) { this.event = event; }
  get text(): string { return tag(this.event); }
}
function read(event: EventValue): string { return new Reader<EventValue>(event).text; }
console.log("events", read({type: "write", value: 3}), read({type: "end", code: "ok"}));
//= events write end

//# constraints and local generics, local functions share the cell of their own instantiation
class Source<T> {
  readonly value: T;
  constructor(value: T) { this.value = value; }
  choose<U>(other: U): (n: number) => T {
    const value = this.value;
    function end(n: number): T { return n === 0 ? value : start(n - 1, other); }
    function start(n: number, ignored: U): T { return end(n); }
    return startHere;
    function startHere(n: number): T { return start(n, other); }
  }
}
function loop<T>(x: T): T {
  const go: (n: number) => T = (n: number): T => n === 0 ? x : go(n - 1);
  return go(3);
}
function named<T>(x: T): T {
  const f = function again(n: number): T { return n === 0 ? x : again(n - 1); };
  return f(2);
}
function enclosing<T>(x: T): T {
  function local<U>(arg: U, n: number): T { return n === 0 ? x : local(arg, n - 1); }
  return local(42, 2);
}
const number = new Source(7).choose("other");
const word = new Source("word").choose(false);
console.log(number(3), word(2), number(1), loop("ok"), named(42), enclosing("done"));
//= 7 word 7 ok 42 done

//# constraints and local generics, primitive constraint values enter primitive and union slots
function text(s: string): string { return s; }
function show(x: number | string | boolean): string { return String(x); }
function pass<S extends string, T extends S>(x: T): string { return text(x); }
function key<K extends string | number>(x: K): string { return show(x); }
function forward<S extends string | number, T extends S>(x: T): S { return x; }
function flag<B extends boolean>(x: B): boolean { return x; }
console.log("keys", pass("yes"), key(0), key("0"), flag(false));
function both(x: string | number): string { return key(x); }
console.log("both", both(7), both("seven"), both(forward<string | number, number>(9)));
//= keys yes 0 0 false
//= both 7 seven 9

//# lowering over the ast, a closure can call itself through an unannotated binding
let n = 0;
let tick = (): void => { if (n < 3) { n++; tick(); } };
tick();
console.log(n);
//= 3

//# lowering over the ast, an arrow function in a method calls the base through super
class A { m(): string { return "A"; } }
class B extends A {
  override m(): string { const f = () => super.m() + "B"; return f(); }
}
console.log(new B().m());
//= AB

//# lowering over the ast, only a captured binding gets a cell
let n = 1; const f = (n: number) => n; console.log(f(2) + n);
//= 3

//# lowering over the ast, shapes the parse tree hid are lowered
class A { ; x: number = 1; ; }
console.log(new A().x);
let n: (number) = 2;
const f: ((x: number) => number) = (x) => x * n;
console.log(f(3));
class Store { get(): number { return 1; } set(v: number): number { return v; } of(): number { return 3; } }
const store = new Store();
console.log(store.get() + store.set(2) + store.of());
let type = 4; let of = 5; let async = 6;
console.log(type + of + async);
//= 1
//= 6
//= 6
//= 15

//# level 3 type representations continued, a class instance or a view enters a union as its member
interface Circle { kind: "circle"; r: number }
interface Square { kind: "square"; side: number }
type Shape = Circle | Square;
interface RoundThing { kind: "circle"; r: number; color: string }
class Disc implements Circle { kind = "circle" as const; constructor(public r: number) {} }
class BigDisc extends Disc { constructor() { super(10); } }
class Tile { kind = "square" as const; constructor(public side: number) {} }
function area(s: Shape): number {
  switch (s.kind) {
    case "circle": return 3 * s.r * s.r;
    case "square": return s.side * s.side;
  }
}
function name(s: Shape): string { return s.kind + ":" + ("r" in s ? "round" : "flat"); }
const d = new Disc(2);
let s: Shape = d;
console.log(area(s) + " " + area(d) + " " + name(d));
const rt: RoundThing = { kind: "circle", r: 2, color: "red" };
console.log(area(rt) + " " + name(rt));
function find(on: boolean): Disc | null { return on ? new Disc(1) : null; }
let ms: Shape | null = find(true);
console.log(ms === null ? -1 : area(ms));
ms = find(false);
console.log(ms === null);
function present(value: Shape | null): number { return !value ? -1 : area(value); }
console.log(present(null), present(d));
function pick(big: boolean): Shape { return big ? new BigDisc() : new Tile(4); }
console.log(area(pick(true)) + " " + area(pick(false)));
const list: Shape[] = [new Disc(1), new Tile(2), rt, { kind: "square", side: 5 }];
class Pushed { kind = "circle" as const; r = 8; }
const pushed: Shape[] = [];
pushed.push(new Pushed());
console.log(area(pushed[0]));
list.push(new BigDisc());
console.log(list.map(area).join(",") + " " + list.map((x) => x.kind).join(","));
interface Holder { shape: Shape; spare?: Shape }
const h: Holder = { shape: new Tile(3), spare: new BigDisc() };
console.log(area(h.shape) + " " + (h.spare === undefined ? 0 : area(h.spare)));
h.shape = new Disc(2);
s = new Disc(1);
if (s.kind === "circle") { s.r = 4; }
console.log(area(h.shape) + " " + area(s) + " " + area(new Tile(6) as Shape));
//= 12 12 circle:round
//= 12 circle:round
//= 3
//= true
//= -1 12
//= 300 16
//= 192
//= 3,4,12,25,300 circle,square,circle,square,circle
//= 9 300
//= 12 48 36

//# level 3 type representations continued, a generic union holds arrays of its type parameters
type Result<T, E = string> = { ok: true; value: T } | { ok: false; error: E };
function ok<T>(value: T): Result<T, never> { return { ok: true, value }; }
function err<E>(error: E): Result<never, E> { return { ok: false, error }; }
function collect<T, E>(results: Result<T, E>[]): Result<T[], E[]> {
  const values: T[] = [];
  const errors: E[] = [];
  for (const result of results) {
    if (result.ok) values.push(result.value); else errors.push(result.error);
  }
  return errors.length > 0 ? err(errors) : ok(values);
}
const all = collect<number, string>([ok(1), ok(2), ok(3)]);
if (all.ok) console.log(all.value.length, all.value[0] + all.value[2]);
const some = collect<number, string>([ok(1), err("bad"), err("worse")]);
if (!some.ok) console.log(some.error.join("; "));
const flags = collect<boolean, string>([ok(true), ok(false)]);
if (flags.ok) console.log(flags.value.length, flags.value[1]);
//= 3 4
//= bad; worse
//= 2 false

//# level 3 type representations continued, a type parameter is narrowed and read at its constraint
class Pt { constructor(readonly x: number) {} }
function num<T>(v: T): number { if (typeof v === "number") return v + 1; return 0; }
function pt<T>(v: T): number { if (v instanceof Pt) return v.x; return -1; }
console.log(num(4) + " " + num("a") + " " + pt(new Pt(3)) + " " + pt(5));
function kind<T>(v: T): string { return typeof v; }
console.log(kind(1) + " " + kind("s") + " " + kind(true) + " " + kind(new Pt(1)) + " " + kind<Pt | undefined>(undefined));
class Stack<T> {
  private items: T[] = [];
  push(v: T): void { this.items.push(v); }
  at(i: number): T | undefined { return i < this.items.length ? this.items[i] : undefined; }
  top(): T { return this.at(this.items.length - 1)!; }
  all(): T[] { const out: T[] = []; for (let i = 0; i < this.items.length; i++) { out.push(this.at(i)!); } return out; }
}
const s = new Stack<number>();
s.push(1); s.push(2);
console.log(s.top() + " " + s.all().join(","));
function must<T>(x: T | undefined): NonNullable<T> { return x!; }
console.log(must<string>("ok"));
function p<T extends string | number>(x: T): void { console.log(x); }
p(5);
p("s");
function q<S extends string>(x: S): string { return "<" + x + ">" + `[${x}]`; }
function r<N extends number, B extends boolean>(n: N, b: B): string { return `${n}/${b}/` + n; }
console.log(q("a") + " " + r(3, true));
//= 5 0 3 -1
//= number string boolean object undefined
//= 2 1,2
//= ok
//= 5
//= s
//= <a>[a] 3/true/3

//# level 3 type representations continued, bare type parameter non null assertion checks presence
function must<T>(value: T): T { return value!; }
console.log(must<string>("ok"));
must<undefined>(undefined);
//^ trap TypeMismatch: main.ts:1:40: expected a value of type NonNullable<T>

//# level 2 Refused for asserting an object type without a distinguishing tag — a missing value is no T where the type given has no undefined
function last<T>(xs: T[]): T { return xs.at(-1) as T; }
last<string>([]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for asserting an object type without a distinguishing tag — a missing value is a T where the type given has undefined
function last<T>(xs: T[]): T { return xs.at(-1) as T; }
console.log(last<string | undefined>([]), last<number>([0]), last<string>([""]) === "");
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 a generic pattern stops where its source has no item
function first<T>(row: Set<T>): T { const [x] = row; return x; }
first(new Set<number>());
//^ trap InvalidArray: main.ts:1:44: InRange

//# level 3 a generic pattern gives undefined for an item its source does not have where its type has undefined
function first<T>(row: Iterable<T>): T { const [x] = row; return x; }
console.log(first<number | undefined>([]), first<string | undefined>([]), first<number>([0]));
//= undefined undefined 0

//# level 3 a generic pattern stops where its source has no item, of a reference type
function first<T>(row: Set<T>): T { const [x] = row; return x; }
first(new Set<string>());
//^ trap InvalidArray: main.ts:1:44: InRange

//# level 3 type representations continued, object types and unions hold arrays of type parameters
interface Bag<T> { items: T[]; label: string }
function make<T>(label: string, first: T): Bag<T> {
  const bag: Bag<T> = { items: [first], label };
  bag.items.push(first);
  return bag;
}
function count<T>(bag: Bag<T>): number { return bag.items.length; }
const b = make("nums", 4);
b.items.push(5);
console.log(b.label + " " + count(b) + " " + b.items[2]);
const s = make<string>("strs", "x");
console.log(s.items.join("") + " " + count(s));
const f = make<boolean>("flags", true);
f.items.push(false);
console.log(f.items.length + " " + f.items[2] + " " + count(f));
function wrap<T>(xs: T[]): { all: T[]; n: number } { return { all: xs, n: xs.length }; }
const w = wrap([1, 2, 3]);
console.log(w.n + " " + w.all[1]);
function maybe<T>(xs: T[], on: boolean): T[] | undefined { return on ? xs : undefined; }
const m = maybe([7, 8], true);
console.log((m === undefined ? -1 : m.length) + " " + (maybe(["a"], false) === undefined));
function either<T>(xs: T[], on: boolean): T[] | number { return on ? xs : xs.length; }
const e1 = either(["p", "q"], true);
const e2 = either(["p", "q"], false);
console.log((typeof e1 === "number" ? "n" : e1.join("+")) + " " + (typeof e2 === "number" ? e2 : -1));
class Node<T> { constructor(readonly value: T) {} }
interface Tree<T> { nodes: Node<T>[]; spare: Node<T>[] | null }
function grow<T>(v: T): Tree<T> { return { nodes: [new Node(v), new Node(v)], spare: null }; }
const t = grow("leaf");
console.log(t.nodes.length + " " + t.nodes[1].value + " " + (t.spare === null));
function gen<T>(t: Tree<T>, v: T): number { t.nodes.push(new Node(v)); t.spare = [new Node(v)]; return t.nodes.length + (t.spare === null ? 0 : t.spare.length); }
console.log(gen(t, "x") + " " + t.nodes[2].value);
function wrapOne<T>(x: T, c: boolean): T | T[] { return c ? x : [x]; }
console.log(typeof wrapOne(1, true));
//= nums 3 5
//= xx 2
//= 3 false 3
//= 3 2
//= 2 true
//= p+q 2
//= 2 leaf true
//= 4 x
//= number

//# level 3 type representations continued, returned method of generic interface produces its instantiated result
interface R<T> { get(): T; }
function f<T>(r: R<T>): () => T { return r.get; }
const n = f<number>({ get() { return 42; } });
const s = f<string>({ get() { return "done"; } });
console.log(n(), s());
//= 42 done

//# level 3 type representations continued, unknown assertion checks the whole value
function read(value: unknown): number { return value as number; }
console.log(read(7));
console.log(read("7"));
//^ trap TypeMismatch: main.ts:1:48: expected a value of type number

//# level 3 type representations continued, unknown holds any value and is read after a narrowing
class Point { constructor(readonly x: number) {} }
class Box<T> { constructor(readonly value: T) {} }
function describe(u: unknown): string {
  if (typeof u === "number") return "number " + (u + 1);
  if (typeof u === "string") return "string " + u.length;
  if (typeof u === "boolean") return "boolean " + (u ? "yes" : "no");
  if (u === null || u === undefined) return "absent";
  if (u instanceof Point) return "point " + u.x;
  if (u instanceof Box) return "box";
  if (u instanceof Error) return "error " + u.message;
  return "other";
}
console.log(describe(41) + ", " + describe("abc") + ", " + describe(true) + ", " + describe(null));
console.log(describe(new Point(3)) + ", " + describe(new Box("q")) + ", " + describe([1, 2]));
const calls: (() => unknown)[] = [() => 1, () => new Point(2), () => { if (calls.length > 0) throw new Error("boom"); return 0; }];
for (const call of calls) {
  try { console.log(describe(call())); } catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
}
let last: unknown = null;
try { throw new Error("kept"); } catch (e) { last = e; }
console.log(last instanceof Error ? last.message : "none");
interface Envelope { tag: string; data: unknown }
const env: Envelope = { tag: "a", data: 3 };
env.data = "now";
console.log(describe(env.data));
const items: unknown[] = [];
items.push(1, "x", new Error("bad"), undefined);
console.log(items.map(describe).join(","));
const box = new Box<unknown>(7);
console.log(describe(box.value));
function withDefault(u: number | string = 5): string { return describe(u); }
function optional(u?: unknown): string { return describe(u); }
console.log(withDefault() + ", " + withDefault("z") + ", " + optional() + ", " + optional(2));
const p = new Point(5);
const same: unknown = p;
console.log(same === p, (same as Point).x, 4 === (4 as unknown));
//= number 42, string 3, boolean yes, absent
//= point 3, box, other
//= number 2
//= point 2
//= caught boom
//= kept
//= string 3
//= number 2,string 1,error bad,absent
//= number 8
//= number 6, string 1, absent, number 3
//= true 5 true

//# type representations continued, unknown is a type argument
function make<T>(): number { return 2; }
function id<T>(x: number): number { return x; }
class Box<T> { v: number = 1; }
console.log(make(), id(3), new Box().v);
const inferred = new Map();
inferred.set(1, "one");
console.log(inferred.has(1));
const m = new Map<unknown, number>();
m.set(1, 2);
m.set(1, 3);
m.set("1", 4);
console.log(m.size, m.get(1), m.get("1"));
//= 2 3 1
//= true
//= 2 3 4

//# level 4 A filter that omits strength cannot promise its type through the interface
// spec: CMP-HIL-006(1,12)
export interface NodeFilter { readonly prefix?: string; }
export interface RuleFilter extends NodeFilter { readonly strength?: readonly string[]; }
function prefixOf(f: NodeFilter): string { return f.prefix ?? "(none)"; }
export function rules(f: RuleFilter): string { return prefixOf(f); }
class Filter implements RuleFilter { readonly prefix = 'VM-LOAD'; } console.log(rules(new Filter()));
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Filter' and the destination is 'RuleFilter'. Declare the optional member in the source type.

//# level 4 A class declaring both optional fields can supply the derived interface
// spec: CMP-HIL-006(1,12)
export interface NodeFilter { readonly prefix?: string; }
export interface RuleFilter extends NodeFilter { readonly strength?: readonly string[]; }
function prefixOf(f: NodeFilter): string { return f.prefix ?? "(none)"; }
export function rules(f: RuleFilter): string { return prefixOf(f); }
class Filter implements RuleFilter { readonly strength?: readonly string[]; readonly prefix = 'VM-LOAD'; } console.log(rules(new Filter()));
//= VM-LOAD

//# views and recursion, derived interface can be read as its base
export interface NodeFilter { readonly prefix?: string; }
export interface RuleFilter extends NodeFilter { readonly strength?: readonly string[]; }
function prefixOf(f: NodeFilter): string { return f.prefix ?? "(none)"; }
export function rules(f: RuleFilter): string { return prefixOf(f); }
const filter: RuleFilter = { prefix: 'VM-LOAD' }; console.log(rules(filter));
//= VM-LOAD

//# level 3 views and recursion, fresh spreads convert elements and readonly views observe writes
interface Named { readonly name: string }
class Entry { name: string = "first"; }
const original = new Entry();
const entries = new Map<string, Entry>();
entries.set("one", original);
const copied: Named[] = [...entries.values()];
entries.clear();
original.name = "second";
console.log(copied[0].name);
const rows: [number, number][] = [[1, 2]];
const view: readonly (readonly [number, number])[] = rows;
rows[0][0] = 3;
rows.push([4, 5]);
console.log(view[0][0] + view[1][1]);
function fresh(): readonly Named[] { return [{name: "fresh"}]; }
console.log(fresh()[0].name);
function copy<T>(values: T[]): unknown[] { return [...values]; }
console.log(copy([7])[0] === 7);
//= second
//= 8
//= fresh
//= true

//# views and recursion, generic map key is read at its stamped type after narrowing
class Lookup<K, V> {
  values = new Map<K, V[]>();
  first(keys: K[]): number {
    const key = keys.at(0);
    if (key === undefined) return 0;
    const values = this.values.get(key) ?? [];
    return values.length;
  }
}
const numbers = new Lookup<number, string>();
numbers.values.set(7, ["a", "b"]);
console.log(numbers.first([7]));
console.log(numbers.first([8]));
console.log(numbers.first([]));
//= 2
//= 0
//= 0

//# views and recursion, interface ancestry uses closed type arguments and reaches transitive bases
import { rules } from "Hierarchy/filters.ts";
console.log(rules({ prefix: "VM-LOAD" }));
//@ Hierarchy/filters.ts
interface Base<T> { readonly prefix?: T; }
interface Middle<T> extends Base<T> { readonly weight?: number; }
interface Filter extends Middle<string> { readonly strict?: boolean; }
function read(f: Base<string>): string { return f.prefix ?? "(none)"; }
export function rules(f: Filter): string { return read(f); }
//= VM-LOAD

//# level 3 views and recursion, nested container methods instantiate at their calls
class Seq<T> {
  value: T;
  constructor(value: T) { this.value = value; }
  chunk(): Seq<T[]> { return new Seq<T[]>([this.value]); }
  zip<U>(other: U): Seq<[T, U]> { return new Seq<[T, U]>([this.value, other]); }
}
const seq = new Seq(3);
console.log(seq.chunk().chunk().value[0][0]);
console.log(seq.zip(4).value[1]);
console.log(seq.zip("five").value[1]);
//= 3
//= 4
//= five

//# level 3 views and recursion, stamped interface slots keep the instance and its field
interface Cell<T> { value: T; read(): T; }
class Store<T> implements Cell<T> {
  value: T;
  constructor(x: T) { this.value = x; }
  read(): T { return this.value; }
  view(): Cell<T> { return this; }
}
class Label extends Store<string> {
  override read(): string { return this.value + "!"; }
}
class Tagged<U> extends Store<string> {
  readonly tag: U;
  constructor(text: string, tag: U) { super(text); this.tag = tag; }
}
function nullable(value: Store<string> | null): Cell<string> | null { return value; }
const store = new Store(2);
const cell: Cell<number> = store;
cell.value = 7;
console.log(cell === store);
console.log(store.read());
console.log(new Store("hello").view().read());
console.log(new Label("label").view().read());
console.log(nullable(new Store("present"))!.read());
console.log(new Tagged("tagged", 1).view().read());
console.log(nullable(null) === null);
const create = (): Store<number> => store;
const factory: () => Cell<number> = create;
console.log(factory === create);
console.log(factory() === store);
//= true
//= 7
//= hello
//= label!
//= present
//= tagged
//= true
//= true
//= true

//# a closure made before the declaration of a `let` or `const` it uses, put in an array
function f(): number { const g = (): number => x; const h = [g]; const x = 1; return h[0]!(); }
console.log(f());
//= 1

//# level 4 A generic identity function can widen its result to unknown
const f = <T>(x:T):T => x; const g = f as <U>(x:U)=>unknown;
console.log(g(1));
//= 1

//# level 4 An assertion cannot turn an unknown result into the input type
const fake = <T>(x: T): unknown => "wrong"; const pretend = fake as <U>(x: U) => U; console.log(pretend(1) + 1);
//! Asserting that a value is callable is not in Caldril at level 4. Pass a function with a declared signature.

//# alone a closure made before the declaration of a variable it uses, and called before it
function g(): number { const f = () => x; let x: number = f(); return f(); } console.log(g());
//^ trap NullDeref: main.ts:1:40: FirstValue before declaration of x

//# alone a closure made before the declaration of a variable it uses, and called before it
class Reader {
    readonly read: () => number;
    constructor(read: () => number) { this.read = read; }
}
function store(read: () => number): Reader { return new Reader(() => read()); }
function forward(read: () => number): Reader { read(); return store(read); }
function example(): number {
    const reader = forward(() => x);
    let x = 2;
    x += 3;
    return reader.read();
}
console.log(example());
//^ trap NullDeref: main.ts:8:34: FirstValue before declaration of x

//# type 'X<string>' is not assignable to type 'Y<string>'
interface X<T> { h<M>(a: M, b: T): [X<M>, T]; }
interface Y<T> { h<M>(a: M, b: T): [Y<M>, M | string]; }
function widen(x: X<string>): Y<string> { return x; }
//! TS2322

//# lowering over the ast, forwarded closure reads the initialized cell
class Reader {
    readonly read: () => number;
    constructor(read: () => number) { this.read = read; }
}
function store(read: () => number): Reader { return new Reader(() => read()); }
function forward(read: () => number): Reader { return store(read); }
function example(): number {
    const reader = forward(() => x);
    let x = 2;
    x += 3;
    return reader.read();
}
console.log(example());
//= 5

//# lowering over the ast, local closure waits for the initializer
function g(): number { const f = () => x; let x: number = 2; return f(); } console.log(g());
//= 2

//# A generic declaration, arrow or bound instance method can occupy a local
function id<T>(v: T): T { return v; }
class C { id<T>(v: T): T { return v; } }
const a = id;
const b = <T>(v: T): T => v;
const c = new C().id;
console.log(a(1), b(2), c(3));
//= 1 2 3

//# parameter
function id<T>(v: T): T { return v; }
function use(f: <T>(v: T) => T): void { console.log(f(1), f("a")); }
use(id);
//= 1 a

//# a named function expression
const f = function last<T>(v: T, n: number): T { return n === 0 ? v : last(v, n - 1); };
console.log(f("a", 3));
//= a

//# level 3 a function expression with type parameters, as a result and a field, with a default
class A { f = function <T>(x: T): T { return x; }; }
function mk(k: number) {
  return function pick<T>(xs: T[], i = k): T | undefined { return i >= xs.length ? pick(xs, 0) : xs[i]; };
}
const self = function me<T>(x: T): boolean { return me === self; };
console.log(new A().f(1), mk(1)(["a", "b"]), mk(5)([1, 2]), self(1));
//= 1 b 1 true

//# level 4 A recursive function expression nests a type argument at each call
const f = function g<T>(x: T, n: number): number { return n > 0 ? g([x], n - 1) : 0; };
console.log(f(1, 2));
//= 0

//# a generic function where a plain function type is expected keeps its identity
function id<T>(x: T): T { return x; }
const same = <T>(x: T): T => x;
const f: (x: number) => number = id;
const o: { h: (x: number) => number } = { h: id };
const g: (x: number) => number = same;
console.log(f(1), f === id, o.h === f, g(2), g === same, [1, 2].map(id).join());
//= 1 true true 2 true 1,2

//# a generic function at two plain function types
function id<T>(x: T): T { return x; }
const f: (x: number) => number = id;
const g: (x: string) => string = id;
console.log(f(1) + 1, g("a"), f === id, g === id);
//= 2 a true true

//# level 2 Refused for assigning a function that requires more arguments than callers supply — arrows without written type parameters where a generic function type is expected
type F = <T>(x: T, y?: T, ...r: number[]) => T;
const f: F = (x, y, ...r) => r.length > 0 ? x : y ?? x;
const o: { f: F } = { f: (x, y) => y ?? x };
class A { k = 2; g: <T>(x: T) => number = x => this.k; }
const none: <T>(x: T) => void = () => { console.log("none"); };
const empty: <T>(x: T) => T[] = () => [];
none(1);
console.log(f(1), f(1, 2), f(1, 2, 3), o.f("a", "b"), new A().g(1), empty(1).length);
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '<T>(x: T, y: T | undefined, ...r: number[]) => T' and the destination is 'F'. Make the extra parameters optional or supply defaults.
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '{ f: <T>(x: T, y: T | undefined) => T; }' and the destination is '{ f: F; }' at 'f'. Make the extra parameters optional or supply defaults.
//! Assigning a function that requires more arguments than callers supply is not in Caldril at level 2. The source type is '<T>(x: T, y: T | undefined) => T' and the destination is 'F'. Make the extra parameters optional or supply defaults.

//# level 4 A recursive arrow nests a type argument at each call
const f: <T>(x: T, n: number) => number = (x, n) => n > 0 ? f([x], n - 1) : 0;
console.log(f(1, 2));
//= 0

//# an initializer of a T passes on a closure that uses its variable
function hold<T>(f: () => T, v: T): T { return v; }
function g<T>(v: T): T { const x: T = hold(() => x, v); return x; }
console.log(g(1));
//= 1

//# generic function value, an optional call checks the present signature and keeps a nullable result
type F = <T>(x:T)=>T;
function id<U>(x:U):U { return x; }
function opt(f:F|null):number { return f?.<number>(5) ?? 0; }
interface Cell { f?:F; }
function read(c:Cell|null):number { return c?.f?.(9) ?? 0; }
class Methods { id<T>(v:T):T { return v; } }
function method(m:Methods|null):number { return m?.id?.(47) ?? 0; }
function maybe<U>(v:U):U|null {return null;}
function test(f:(<T>(v:T)=>T|null)|null):number { return f?.(8) ?? 3; }
console.log(opt(id), opt(null));
console.log(read({f:id}), read({}), read(null));
console.log(method(new Methods()), method(null));
console.log(test(maybe), test(null));
//= 5 0
//= 9 0 0
//= 47 0
//= 3 3

//# level 4 A type predicate cannot certify every generic instantiation
function same(f: <T>(v: T) => unknown): f is <T>(v: T) => T { return true; }
const f = <T>(x: T): unknown => "bad";
if (same(f)) console.log(f(1) + 1);
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# level 3 A stored generic function has optional, default and rest parameters.
// spec: CMP-HIL-014(1)
type Tell = <T>(x: T, y?: T, ...more: number[]) => string;
function tell<T>(x: T, y?: T, ...more: number[]): string { return `${typeof x} ${typeof y} ${more.length}`; }
const held: Tell = tell;
const table: { tell: Tell } = { tell };
console.log(held(1), held("a", "b", 3, 4), table.tell(true, false), held === tell);
let asked = 0;
function next(): number { return ++asked; }
function count<T>(x: T, n = next()): number { return n; }
const counter = count;
console.log(counter("a"), counter("a", 9), counter(1), asked);
class Repeat {
  constructor(readonly times: number) {}
  of<T>(x: T, n = this.times): T[] { const all: T[] = []; for (let i = 0; i < n; i++) all.push(x); return all; }
}
const source = new Repeat(2);
const repeat = source.of;
console.log(source.of("z").join(), repeat(7, 1).join());
//= number undefined 0 string string 2 boolean boolean 0 true
//= 1 9 2 2
//= z,z 7

//# A stored generic function has up to sixteen type parameters.
function last<A, B, C, D, E, F, G, H>(a: A, b: B, c: C, d: D, e: E, f: F, g: G, h: H): H { return h; }
const kept = [last];
console.log(kept[0]!(1, 2, 3, 4, 5, 6, 7, "h"));
const four = <A, B, C, D>(a: A, b: B, c: C, d: D): [A, B, C, D] => [a, b, c, d];
console.log(four(1, "b", true, "d")[3]);
//= h
//= d

//# level 4 A stored function can have more than sixteen type parameters
const f = <A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q>(a: A, i: I): I => i;
console.log(f(1, 2));
//= 2

//# A generic function stored, passed or returned as a value gives what its signature says its containers hold
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
interface Factory<T> { make<U>(t:T, u:U): Box<[T,U]>; }
const f:Factory<number> = { make<U>(t:number, u:U): Box<[number,U]> {
  return box<[number,U]>([t,u]);
}};
console.log(open(f.make(1,2), ([a,b]) => a+b));
//= 3

//# level 3 A generic function stored, passed or returned as a value gives what its signature says its containers hold
function build<T>(value: T): (T | undefined)[] { return [value]; }
const stored: <U>(value: U) => (U | undefined)[] = build;
console.log(stored("s")[0], stored(2)[0]! + 1);
//= s 3

//# a stored generic function uses its type parameter as a collection key
const f = <K>(k: K): number => new Set<K>([k]).size; console.log(f(1));
//= 1

//# a generic function read as a value uses its type parameter as a collection key
function g<T>(x:T):boolean { const s = new Set<T>(); s.add(x); return s.has(x); } const f = g;
console.log(f(1), f("a"));
//= true true

//# compile A structural generic method may return a type selected by a tuple of keys
interface MultiKeyMap<Keys extends readonly unknown[], Value> {
  get<Key extends GetKeys<Keys>>(...key: Key): GetResult<Keys, Key, Value>;
}
type GetKeys<Keys extends readonly unknown[]> = Keys extends [...infer Remain, infer _] ? Keys | GetKeys<Remain> : Keys;
type GetResult<Id extends readonly unknown[], Args extends GetKeys<Id>, Value> =
  Args extends Id ? Value | undefined : Id extends [...Args, ...infer Rest] ? Iterable<[...Rest, Value]> : never;
function take(x: MultiKeyMap<[id1: string, id2: string], object>): void { }

//# A generic class's instance is read as an object type that has a method with type parameters of its own
class Box<T> { items: T[] = []; pass<U>(u: U): U { return u; } }
interface Passer { pass<U>(u: U): U; }
const p: Passer = new Box<number>(); const q: Passer = new Box<string>();
console.log(p.pass(1), q.pass("a"));
//= 1 a

//# Such a method overrides the one of a class without type parameters
interface I { id<U>(u: U): U } class A { id<U>(u: U): U { return u; } } class Box<T> extends A { t: T | undefined; override id<U>(u: U): U { return u; } } const i: I = new Box<number>(); console.log(i.id(2)); const j: I = new A(); console.log(j.id("x"));
//= 2
//= x

//# level 2 Refused for exposing a class accessor as a data property — Such a method of a generic class gives a Map of both type parameters
interface Repo<T> { group<K>(key: (t: T) => K): Map<K, T[]>; readonly size: number }
class R<T> implements Repo<T> { constructor(private ts: T[]) {} get size(): number { return this.ts.length; }
  group<K>(key: (t: T) => K): Map<K, T[]> { const m = new Map<K, T[]>(); for (const t of this.ts) { const k = key(t); const l = m.get(k); if (l) l.push(t); else m.set(k, [t]); } return m; } }
const r: Repo<number> = new R([1, 2, 3]); const s: Repo<string> = new R(["aa", "b", "cc"]);
console.log([...r.group(n => n % 2 === 0)].map(([k, v]) => `${k}:${v.join("")}`).join(" "), r.size);
console.log([...s.group(n => n.length)].map(([k, v]) => `${k}:${v.join("")}`).join(" "), s.size);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'R<number>' and the destination is 'Repo<number>' at 'size'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'R<string>' and the destination is 'Repo<string>' at 'size'. Declare the accessor in the exposed type.

//# Generic code calls such a method through its constraint
interface Passer { pass<U>(u: U): U; }
class Box<T> { items: T[] = []; pass<U>(u: U): U { return u; } }
function go<P extends Passer>(p: P): number { return p.pass(41) + 1; }
console.log(go(new Box<string>()));
//= 42

//# Such a method uses the instance's type arguments, its override's body and its own type arguments
interface M { map<U>(f: (x: number) => U): U[] }
class Box<T> { constructor(protected xs: T[]) {} map<U>(f: (x: T) => U): U[] { return this.xs.map(f); } }
class Rev<T> extends Box<T> { override map<U>(f: (x: T) => U): U[] { return super.map(f).reverse(); } }
class N extends Rev<number> { }
const all: M[] = [new Box([1, 2]), new Rev([1, 2]), new N([5, 6])];
for (const b of all) console.log(b.map(x => "v" + x).join(), b.map(x => x * 2).join());
function use<X extends M>(x: X): string { return x.map(n => n + 1).join(); }
console.log(use(new Box([1, 2])));
//= v1,v2 2,4
//= v2,v1 4,2
//= v6,v5 12,10
//= 2,3

//# An interface whose method with type parameters of its own gives the interface again
interface Option<T> { map<U>(f: (x: T) => U): Option<U>; flatMap<U>(f: (x: T) => Option<U>): Option<U>; getOrElse(d: T): T }
class Some<T> implements Option<T> {
  constructor(private readonly v: T) {}
  map<U>(f: (x: T) => U): Option<U> { return new Some(f(this.v)); }
  flatMap<U>(f: (x: T) => Option<U>): Option<U> { return f(this.v); }
  getOrElse(d: T): T { return this.v; }
}
class None<T> implements Option<T> {
  map<U>(f: (x: T) => U): Option<U> { return new None<U>(); }
  flatMap<U>(f: (x: T) => Option<U>): Option<U> { return new None<U>(); }
  getOrElse(d: T): T { return d; }
}
function parse(s: string): Option<number> { const n = Number(s); return Number.isNaN(n) ? new None<number>() : new Some(n); }
for (const s of ["4", "x"])
  console.log(parse(s).map(n => n * 2).flatMap(n => n > 5 ? new Some("big" + n) : new None<string>()).getOrElse("none"));
//= big8
//= none

//# The same of an object literal at a type alias
type C<T> = { readonly x: T; map<U>(f: (x: T) => U): C<U> };
function make<T>(x: T): C<T> { return { x, map<U>(f: (x: T) => U): C<U> { return make(f(x)); } }; }
console.log(make(1).map(x => x + 1).map(x => "v" + x).x);
//= v2

//# Such a method gives a tuple of both type parameters
interface P<T> { pair<U>(u: U): [T, U] }
class Box<T> implements P<T> { constructor(readonly t: T) {} pair<U>(u: U): [T, U] { return [this.t, u]; } }
const p: P<string> = new Box("a");
console.log(p.pair(1)[1]);
//= 1

//# a stored generic held at a generic function type builds a Set of its elements
const has = <T>(list: T[], x: T): boolean => new Set(list).has(x);
const held: <T>(list: T[], x: T) => boolean = has;
console.log(held([1], 1));
//= true

//# an override may build containers of T[K] that the method it overrides does not
class A { m<T extends { q: number }, K extends keyof T>(x: T, k: K): number { return 1; } }
class B extends A { override m<T extends { q: number }, K extends keyof T>(x: T, k: K): number { const v: T[K][] = [x[k], x[k]]; return v.length; } }
class Base<E> { check<K extends keyof E>(k: K): number { return 5; } }
class Derived<T> extends Base<T> { override check<P extends keyof T>(k: P): number { const a: T[P][] = []; return a.length; } }
type One = { n: number };
const all: A[] = [new A(), new B()];
const checks: Base<One>[] = [new Base<One>(), new Derived<One>()];
console.log(all.map(a => a.m({ q: 1 }, "q")).join(), checks.map(c => c.check("n")).join());
//= 1,2 5,0

//# level 4 An override may store a generic argument alongside undefined
class A { m<T>(x: T): number { return 1; } }
class B extends A { override m<T>(x: T): number { const v: (T | undefined)[] = [x]; return v.length; } }
const a: A = new B(); console.log(a.m(1));
//= 1

//# For a receiver of type `T | undefined`, an optional chain recovers the constrained `T` on the present branch before reading a member or calling a …
interface Named { name: string; text(): string }
class C { name = "a"; text(): string { return "b"; } }
function read<T extends Named>(v: T | undefined): string { return v?.name ?? "none"; }
function call<T extends Named>(v: T | undefined): string { return v?.text() ?? "none"; }
console.log(read(new C()), call(new C()), read<C>(undefined));
//= a b none

//# An absent receiver skips argument evaluation.
interface Named { text(n: number): string }
class C { text(n: number): string { return "b"; } }
function say(): number { console.log("evaluated"); return 1; }
function call<T extends Named>(v: T | undefined): string { return v?.text(say()) ?? "none"; }
console.log(call<C>(undefined));
//= none

//# `Node<T> | null`
class Node<T> { constructor(readonly value: T, readonly next: Node<T> | null) {} }
const n = new Node(1, new Node(2, null));
console.log(n.next?.value);
//= 2

//# `T | undefined`
function first<T>(xs: readonly T[]): T | undefined { return xs.length > 0 ? xs[0] : undefined; }
console.log(first(["a"])); console.log(first<string>([]));
//= a
//= undefined

//# A conversion between two types that has no built conversion is refused where the value flows
function sum(...values: number[]): number { return values.length; } console.log(sum(...["bad"]));
//! TS2345

//# level 3 A definition gives a container of NonNullable<T> as its caller holds it
function f<T>(x: T): Map<string, NonNullable<T>> { return new Map([["a", x!]]); } console.log(f<number | null>(3).get("a"));
//= 3

//# level 3 A function of a library that takes NonNullable<T> is given a value of the present type
import { f } from "Lib/lib.ts"; console.log(f<number | null, number>(3, x => x + 1));
//@ Lib/lib.ts
export function f<T, R>(x: T, g: (x: NonNullable<T>) => R): R { return g(x!); }
//= 4

//# level 4 A read preserves null in a wider instance view
class B<K, V> { constructor(public k: K, public v: V) { } } const made = new B(3, null); const b: B<number, number | null> = made; console.log(b.v);
//= null

//# level 4 Refuse the unchecked index in the generic base library
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { type Base, Der } from "Bases/lib.ts";
const b: Base<string | number> = new Der<number>(1); console.log(b.get());
//@ Bases/lib.ts
export class Base<T> { constructor(readonly v: T) {} get(): T { return this.v; } }
export class Der<T> extends Base<T> {}
export class Pair<A, B> extends Der<B[]> { constructor(readonly a: A, b: B[]) { super(b); } }
export class Opt extends Base<number | undefined> {}
export function read(b: Base<number>): number { return b.get(); }
export function first(b: Base<number[]> | null): number { return b === null ? 0 : b.get()[0]; }
export function present(b: Base<number | undefined>): boolean { return b.get() !== undefined; }
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 3 Read a number through the wider readonly generic base
// spec: CMP-HIL-005(2,6), CMP-HIL-006(1)
import { type Base, Der } from "Bases/lib.ts";
const b: Base<string | number> = new Der<number>(1); console.log(b.get());
//@ Bases/lib.ts
export class Base<T> { constructor(readonly v: T) {} get(): T { return this.v; } }
export class Der<T> extends Base<T> {}
export class Pair<A, B> extends Der<B[]> { constructor(readonly a: A, b: B[]) { super(b); } }
export class Opt extends Base<number | undefined> {}
export function read(b: Base<number>): number { return b.get(); }
export function first(b: Base<number[]> | null): number { return b === null ? 0 : b.get()[0]; }
export function present(b: Base<number | undefined>): boolean { return b.get() !== undefined; }
//= 1

//# level 4 An awaited alias cannot write null into a numeric dictionary
const p = Promise.resolve<Record<string, number>>({}); const q: Promise<Record<string, number | null>> = p;
(await q).a = null; console.log((await p).a ?? 0);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Record<string, number>' and the destination is 'Record<string, number | null>'. Write through the original type or make a separate copy.

//# level 4 An array keeps its object identity in a union
class Animal { } class Dog extends Animal { } const dogs: Dog[] = [new Dog()]; const u: number | Animal[] = dogs; console.log(typeof u);
//= object

//# A conversion between two types that has no built conversion is refused where the value flows
class A { x = 1; } class B { x = 2; } function f(a: A): void {} const b: [B] = [new B()]; f(...b);
//! Passing an unrelated class as 'A' is not in Caldril at level 4. 'B' is not 'A' or a class derived from it. Use a common interface or construct the requested class.

//# readonly member view, class into nullable and literal into primitive
class Item { n = 3; }
interface Wide { readonly item: Item | null; readonly kind: string; }
class Narrow implements Wide { readonly item = new Item(); readonly kind = "a" as const; }
function show(view: Wide, expected: Item): void {
    console.log(view.kind, view.item?.n ?? 0, view.item === expected);
}
const narrow = new Narrow();
show(narrow, narrow.item);
//= a 3 true

//# `typeof x === "number"` … narrow a value of a type parameter to `T & number`
function next<T>(x: T): number { return typeof x === "number" ? x + 1 : 0; }
console.log(next(3)); console.log(next("a"));
//= 4
//= 0

//# `x instanceof Pt` narrow a value of a type parameter to … `T & Pt`
class Pt { constructor(readonly x: number) {} }
function read<T>(x: T): number { return x instanceof Pt ? x.x : 0; }
console.log(read(new Pt(3))); console.log(read("a"));
//= 3
//= 0

//# level 3 `x!` and `NonNullable<T>` on a `T | undefined` check presence
function need<T>(x: T | undefined): NonNullable<T> { return x!; }
console.log(need("a"));
console.log(need<string>(undefined));
//^ trap TypeMismatch: main.ts:1:61: expected a value of type NonNullable<T>

//# accepted forms, a library function takes a type parameter at its primitive constraint
const parse = <T extends string | number>(x: T): number => Number(x);
const count = <T extends boolean | bigint>(x: T): number => Number(x);
const hex = <T extends "1" | "0x3">(x: T): number => Number(x);
console.log(parse("1"), count(true), count(3n), hex("0x3"));
function use<T extends number>(xs: number[], s: string, n: T): string {
  return `${xs.slice(n).length} ${xs.splice(n, 1).length} ${s.slice(n)} ${Math.max(n, 2)} ${Math.abs(n) / 2 + 1}`;
}
console.log(use([1, 2], "ab", 1));
//= 1 1 3 3
//= 1 1 b 2 1.5

//# constraints and local generics, a function constraint is called through its type parameter
function apply<T extends (a: number) => number>(f: T): number { return f(1); }
const triple = (a: number) => a * 3;
console.log(apply(x => x + 1), apply(triple), apply(() => 5));
function outer<G extends (a: number) => number>(f: G): number { return apply(f); }
console.log(outer(x => x + 8));
function once<F extends () => void>(f: F): F { f(); return f; }
once(() => console.log("called"));
function maybe<F extends (a: number) => number>(f?: F): number { return f !== undefined ? f(2) : 0; }
console.log(maybe(), maybe(x => x * 2));
function each<F extends (a: number) => number>(f: F): string { return [1, 2].map(f).join(); }
console.log(each(x => x + 10));
function stored<F extends (a: number) => number>(f: F): (a: number) => number { const held: (a: number) => number = f; return held; }
console.log(stored(x => x - 1)(1));
class Holder<F extends (text: string) => string> { constructor(readonly f: F) {} run(text: string): string { return this.f(text); } }
console.log(new Holder((text: string) => text + "!").run("hey"));
//= 2 3 5
//= 9
//= called
//= 0 4
//= 11,12
//= 0
//= hey!

//# A value of `S extends string` (or `number`, `boolean`) joins a template literal and `+`
function s<S extends string>(x: S): string { return `<${x}>` + x + "!"; }
function n<N extends number>(x: N): string { return `<${x}>`; }
function add<N extends number>(x: N): number { return x + 1; }
function b<B extends boolean>(x: B): string { return `<${x}>`; }
console.log(s("a")); console.log(n(1)); console.log(add(1)); console.log(b(true));
//= <a>a!
//= <1>
//= 2
//= <true>

//# at a representable union constraint (`T extends string | number`), a template substitution or `String(value)` converts the actual member by its …
function f<T extends string | number>(x: T): string { return `${x} ` + String(x); }
console.log(f("a")); console.log(f(1e21));
//= a a
//= 1e+21 1e+21

//# level 4 A named function returning a number satisfies a wider result constraint
function g<F extends (a: number) => number | string>(f: F): number | string { return f(1); }
const inc: (a: number) => number = a => a + 1;
console.log(g(inc));
//= 2

//# a linked object can be read through a wider readonly view
import { makeSmall } from "Views/provider.ts";
interface LocalSmall { readonly n: number; }
interface Wide { readonly n: number | string; }
interface Wrapped { readonly value: Wide; }
const small: LocalSmall = makeSmall();
const source = { value: small };
const wrapped: Wrapped = source;
console.log(wrapped.value.n);
//@ Views/provider.ts
export interface Small { readonly n: number; }
export function makeSmall(): Small { return { n: 5 }; }
//= 5

//# level 4 An iterable constraint preserves the argument type
function f<I extends Iterable<string>>(x: I): I { for (const _ of x) { } return x; } console.log(f(["a"]).join());
//= a

//# level 4 An arrow may return a narrower result than its constraint
function apply<T extends (a: number) => number | string>(f: T): number | string { return f(1); }
console.log(apply((a: number) => a + 1));
//= 2

//# level 4 A class can satisfy both arms of a structural union constraint
interface P { x: number } interface Q { y: number } function f<T extends P | Q>(t: T): number { return "x" in t ? t.x : t.y; } class R { x = 1; y = 2; } console.log(f<R>(new R()));
//= 1

//# level 4 An unchecked first item of a generic array needs a presence proof
function t<T extends readonly { a: number; s?: string }[]>(x: T) { return x[0].a; } t([{ a: 1, s: 'q' }]);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 4 A checked read handles an absent first element
function t<T extends readonly { a: number; s?: string }[]>(x: T) { return x.at(0)?.a ?? 0; } console.log(t([{ a: 1, s: 'q' }]));
//= 1

//# accepted forms, an unread constraint takes any argument
function same<T extends { length: number }>(x: T): T { return x; }
console.log(same("ab"), same([1, 2]).length);
//= ab 2

//# readonly member view, generic class supplies the nested view at its type argument
interface Payload { readonly count: number | string; }
interface Wide { readonly value: Payload; }
class Count { count = 8; }
class Holder<T> { constructor(readonly value: T) {} }
function show(holder: Wide, count: Count): void {
    console.log(holder.value.count, holder.value === count);
}
const count = new Count();
show(new Holder<Count>(count), count);
//= 8 true

//# the concrete argument must supply that interface’s slots
interface HasN { readonly n: number }
function read<T extends HasN>(x: T): number { return x.n; }
class C { readonly n = 7; }
console.log(read(new C())); console.log(read({ n: 8 }));
//= 7
//= 8

//# The member rules apply at the bound’s substituted type arguments
interface Holder<V> { readonly v: V }
function read<V, H extends Holder<V>>(h: H): V { return h.v; }
class S { readonly v: string = "a"; }
console.log(read<string, S>(new S()));
//= a

//# level 4 A writable view must preserve literal discriminants
interface Kinded { kind: string }
interface A { kind: "a" }
function set<T extends Kinded>(x: T): void { x.kind = "b"; }
const a: A = { kind: "a" };
set(a);
console.log(a.kind);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The slot holds '"a"'. The value '"b"' fits only in what the type parameter asks for, where it can be written. Write through the original type or make a separate copy.

//# constraints and local generics, readonly alias arms keep the value across a join and return
type Maybe<T> = { readonly kind: "yes"; readonly value: T } | { readonly kind: "no" };
function some<T>(x: T): Maybe<T> { return { kind: "yes", value: x }; }
function none<T>(): Maybe<T> { return { kind: "no" }; }
function maybe<T>(x: T | undefined): Maybe<T> { return x === undefined ? none() : some(x); }
function widen(x: Maybe<number>): Maybe<number | undefined> { return x; }
function show(x: Maybe<number | undefined>): string {
  return x.kind === "no" ? "no" : x.value === undefined ? "absent" : String(x.value);
}
console.log("maybe", show(widen(maybe(0))), show(maybe<number>(undefined)), show(some(undefined)));
//= maybe 0 no absent

//# generic corpus gap, generic dispatch passes the selected payload to the override
type Events = { count: number; title: string };
class Base<E> {
  show<K extends keyof E>(k: K, v: E[K], f: (x: E[K]) => void): void { f(v); }
}
class Derived<T> extends Base<T> {
  override show<P extends keyof T>(k: P, v: T[P], f: (x: T[P]) => void): void {
    console.log("derived"); f(v);
  }
}
function use(b: Base<Events>): void { b.show("count", 4, n => console.log(n + 1)); }
use(new Derived<Events>());
//= derived
//= 5

//# level 3 generic corpus gap, subclass reads the base map at its own binders
interface Entry<V> { value: V }
class Cache<K,V> {
  entries = new Map<K,Entry<V>>();
  store(k: K, value: V): void { this.entries.set(k, { value }); }
}
class Derived<A,B> extends Cache<B,A> {
  read(k: B): A { return this.entries.get(k)!.value; }
}
const cache = new Derived<number,string>();
cache.store("a", 17);
console.log(cache.read("a"));
//= 17

//# In, at their instantiations
interface Cell<T> { value: T }
type Pair<A, B> = { readonly first: A; readonly second: B };
const c: Cell<number> = { value: 1 }; const p: Pair<string, number> = { first: "a", second: 1 };
console.log(c.value); console.log(p.first);
//= 1
//= a

//# level 3 a value passes between generic and closed code, alone or in an array, as it is
interface Cell<T> { value: T }
function same<T>(c: Cell<T>): Cell<T> { return c; }
function last<T>(cs: Cell<T>[]): Cell<T> { return cs[cs.length - 1]!; }
const c: Cell<number> = { value: 1 }; const cs: Cell<number>[] = [c];
const s: Cell<number> = same(c);
s.value = 3;
console.log(s === c); console.log(last(cs).value); console.log(c.value);
//= true
//= 3
//= 3

//# level 4 A generic override can wrap its type argument in an array
class Seq<T> {
  readonly items: T[];
  constructor(items: T[]) { this.items = items; }
  wrap<S>(tag: S): Seq<T[]> { return new Seq<T[]>([this.items]); }
}
class Tagged<T> extends Seq<T> {
  override wrap<S>(tag: S): Seq<T[]> { return new Seq<T[]>([]); }
}
const seq: Seq<number> = new Tagged([1]);
console.log(seq.wrap("x").items.length);
//= 0

//# level 4 A recursive override can wrap its type argument
class Box<T> { item: T; constructor(item: T) { this.item = item; } } class A { m<U>(n: number, x: U): number { return 0; } } class B extends A { override m<U>(n: number, x: U): number { return n > 0 ? this.m<Box<U>>(n - 1, new Box<U>(x)) : 1; } } class C extends B { override m<U>(n: number, x: U): number { return 2; } } console.log(new B().m<number>(2, 1));
//= 1

//# compile Mutually recursive generic calls compile without infinite specialization
function grow<T>(cb:<U>(x:U)=>void,x:T):void {cb([x]);} const cb = <K>(v:K):void=>grow(cb,v); cb(1);

//# level 4 A bounded generic callback cycle preserves its changing argument
let depth = 0;
function grow<T>(cb: <U>(x: U) => void, x: T): void { if (++depth < 4) cb([x]); }
const cb = <K>(v: K): void => grow(cb, v);
cb(1);
console.log(depth);
//= 4

//# level 4 A bounded cycle may nest a type argument
class Box<T> { value: T; constructor(value: T) { this.value = value; } } function f<T>(n: number, x: T): number { return n > 0 ? g<Box<T>>(n - 1, new Box<T>(x)) : n; } function g<U>(n: number, x: U): number { return f<U>(n, x); } console.log(f(2, "a"));
//= 0

//# level 3 views and recursion, own generic method at a larger class argument is stamped by its calls
class Seq<T> {
  readonly items: T[];
  constructor(items: T[]) { this.items = items; }
  split<S>(separator: S, equals: (item: T, separator: S) => boolean): Seq<T[]> {
    const groups: T[][] = [[]];
    for (const item of this.items) {
      if (equals(item, separator)) groups.push([]);
      else groups[groups.length - 1].push(item);
    }
    return new Seq<T[]>(groups);
  }
}
const words = new Seq(["a", "b", "|", "c"]).split("|", (item, separator) => item === separator);
console.log(words.items.length, words.items[0].join(""), words.items[1].join(""));
const nested = words.split(0, (group, size) => group.length === size);
console.log(nested.items.length, nested.items[0][1][0]);
//= 2 ab c
//= 1 c

//# level 3 `Seq<T>.chunk(): Seq<T[]>`
class Seq<T> {
  constructor(readonly items: readonly T[]) {}
  chunk(): Seq<T[]> { return new Seq(this.items.map(x => [x])); }
  zip<U>(other: Seq<U>): Seq<[T, U]> { return new Seq(this.items.map((x, i): [T, U] => [x, other.items[i]!])); }
  split<S>(separator: S): Seq<T[]> { return new Seq([[...this.items]]); }
}

const c = new Seq([1, 2]).chunk();
console.log(c.items.length); console.log(c.items[0]!.length);
//= 2
//= 1

//# level 3 `zip<U>(): Seq<[T, U]>`
class Seq<T> {
  constructor(readonly items: readonly T[]) {}
  chunk(): Seq<T[]> { return new Seq(this.items.map(x => [x])); }
  zip<U>(other: Seq<U>): Seq<[T, U]> { return new Seq(this.items.map((x, i): [T, U] => [x, other.items[i]!])); }
  split<S>(separator: S): Seq<T[]> { return new Seq([[...this.items]]); }
}

const [n, s] = new Seq([1, 2]).zip(new Seq(["a", "b"])).items[0]!;
console.log(`${n}${s}`);
//= 1a

//# level 4 A bounded polymorphic recursion terminates
function grow<T>(x: T, n: number): number { return n === 0 ? 0 : grow([x], n - 1); }
console.log(grow(1, 3));
//= 0

//# `T[]` and `readonly T[]` in generic functions, methods and classes have the array operations
function push<T>(xs: T[], x: T): number { xs.push(x); return xs.length; }
class Ops { rest<T>(xs: readonly T[]): T[] { return xs.slice(1); } }
class Stack<T> { private readonly xs: T[] = []; add(x: T): this { this.xs.push(x); return this; } pop(): T | undefined { return this.xs.pop(); } }
function find<T>(xs: readonly T[], x: T): boolean { return xs.map(y => y).filter(y => y === x).length === 1; }
console.log(push([1, 2], 3)); console.log(new Ops().rest([1, 2, 3]).length); console.log(new Stack<number>().add(1).pop()); console.log(find(["a"], "a")); console.log([..."a"].length);
//= 3
//= 2
//= 1
//= true
//= 1

//# Search uses equality for the instantiated elements
function at<T>(xs: readonly T[], x: T): number { return xs.indexOf(x); }
function has<T>(xs: readonly T[], x: T): boolean { return xs.includes(x); }
console.log(at(["a", "b"], ["b"].join(""))); console.log(at([NaN], NaN)); console.log(has([NaN], NaN)); console.log(at([0], -0));
//= 1
//= -1
//= true
//= 0

//# level 4 Class constraints require actual instances and checked array reads
class Tag { n = 1; }
class Other { n = 7; }
interface Numbered { n: number }
class Holder<X> { constructor(readonly x: X) {} }
class Box<T extends Tag> { constructor(readonly t: T) {} }
function read<T extends Tag>(t: T): number { return t.n; }
function first<T extends readonly Tag[]>(t: T): number { return t[0].n; }
function either<T extends Tag | string>(t: T): number { return typeof t === "string" ? 0 : t.n; }
function held<T extends Holder<number>>(t: T): number { return t.x; }
function mapped<T extends Map<string, Tag>>(t: T): number { return t.size; }
const like: Numbered = { n: 9 };
const others: Other[] = [new Other()];
read({ n: 5 }); read(new Other()); read(like); new Box(new Other()); first(others); either(new Other()); held({ x: 3 });
mapped(new Map<string, Other>());
class Sub extends Box<Other> { constructor() { super(new Other()); } }
new Sub();
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ n: number; }' and the destination is 'Tag'. Construct an instance with new.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Other' and the destination is 'Tag'. Construct an instance with new.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Numbered' and the destination is 'Tag'. Construct an instance with new.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Other' and the destination is 'Tag'. Construct an instance with new.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Other' and the destination is 'string | Tag'. Construct an instance with new.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'Holder<number>'. Construct an instance with new.
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'Other' and the destination is 'Tag'. Construct an instance with new.

//# level 4 A class constraint accepts derived instances and checked array reads
class Tag { n = 1; }
class Other extends Tag { n = 7; }
function read<T extends Tag>(t: T): number { return t.n; }
function first<T extends readonly Tag[]>(t: T): number { return t.at(0)?.n ?? 0; }
console.log(read(new Other()), first([new Tag()]));
//= 7 1

//# level 3 A class as the constraint takes its instances and those of the classes derived from it
class Tag { n = 1; }
class Sub extends Tag { m = 2; }
class Holder<X> { constructor(readonly x: X) {} }
class Numbers extends Holder<number> {}
abstract class Link<T extends Link<T>> { abstract next(): T; }
class Chain extends Link<Chain> { constructor(readonly at: number) { super(); } next(): Chain { return new Chain(this.at + 1); } }
function read<T extends Tag>(t: T): number { return t.n; }
function pass<T extends Tag, U extends T>(t: T, u: U): number { return read(t) + read(u); }
function first<T extends readonly Tag[]>(t: T): number { return t[0].n; }
function held<T extends Holder<number>>(t: T): number { return t.x; }
function mapped<T extends Map<string, Tag>>(t: T): number { return t.size; }
function follow<T extends Link<T>>(t: T): T { return t.next().next(); }
function count<T extends Tag>(all: readonly T[]): number { return all.length; }
console.log(read(new Tag()), pass(new Tag(), new Sub()), first([new Sub()]), held(new Numbers(4)), mapped(new Map<string, Tag>()), follow(new Chain(0)).at, count([]));
//= 1 2 1 4 0 2 0

//# level 4 A generic reader can traverse an empty array of class instances
class Tag { n = 1; }
function total<T extends Tag>(all: readonly T[]): number { let sum = 0; for (const t of all) sum += t.n; return sum; }
console.log(total<Tag>([]), total([]));
//= 0 0

//# A class instance for a constraint that is an object type or a primitive
interface Named { n: number; up(k: number): number }
class A { n = 4; up(k: number): number { return k + this.n; } }
class G<V> { constructor(public n: V) {} up(k: number): number { return k; } }
function f<T extends Named | string | number>(t: T): number { return typeof t === "string" || typeof t === "number" ? 0 : t.n + t.up(1); }
function through<U extends Named | string>(u: U): number { return f(u); }
class Box<T extends Named | string> { constructor(readonly t: T) {} get(): number { const t = this.t; return typeof t === "string" ? 0 : t.n; } }
console.log(f(new A()), f("a"), f(new G<number>(3)), through(new A()), new Box(new A()).get());
//= 9 0 4 9 4

//# level 4 A derived class satisfies an intersection of a class and an interface
interface Shape { area(): number; } class Named { name = "n"; } class Sq extends Named implements Shape { area(): number { return 4; } }
function f<T extends Shape & Named>(t: T): string { return t.name + t.area(); }
console.log(f(new Sq()));
//= n4

//# an override with a type parameter of its own gives an object type that names the class's
class A<K> { constructor(readonly k: K) {} pair<T>(x: T): { a: K; b: T[] } { return { a: this.k, b: [x] }; } }
class B<K> extends A<K> { override pair<T>(x: T): { a: K; b: T[] } { return { a: this.k, b: [x, x] }; } }
class C extends A<number> { override pair<T>(x: T): { a: number; b: T[] } { return { a: this.k + 1, b: [] }; } }
const xs: A<number>[] = [new A(1), new B(2), new C(3)];
for (const x of xs) { const p = x.pair("s"); const q = x.pair(7); console.log(p.a, p.b.join(), q.a, q.b.join()); }
const s: A<string> = new B("k"); console.log(s.pair(true).a.length, s.pair(true).b.length);
//= 1 s 1 7
//= 2 s,s 2 7,7
//= 4  4 
//= 1 2

//# an override may write the object type through a generic interface
interface P<K> { a: K }
class A { pair<T>(x: T): { a: number } { return { a: 1 }; } }
class C extends A { override pair<T>(x: T): P<number> { return { a: 2 }; } }
for (const x of [new A(), new C()]) console.log(x.pair("").a);
//= 1
//= 2

//# an override gives such object types in arrays and functions
class A<K> { constructor(readonly k: K) {} pair<T>(x: T): { a: K }[] { return [{ a: this.k }]; } f<T>(x: T): (() => { a: K }) | undefined { return undefined; } }
class C extends A<number> { override pair<T>(x: T): { a: number }[] { return []; } override f<T>(x: T): (() => { a: number }) | undefined { return () => ({ a: this.k }); } }
for (const x of [new A(1), new C(3)]) console.log(x.pair("").length, x.f(1)?.().a);
//= 1 undefined
//= 0 3

//# an override takes such object types in generic classes and callbacks
class Box<T> { constructor(readonly v: T) {} }
class A<K> { constructor(readonly k: K) {} m<T>(b: Box<{ a: K }>, f: (x: { a: K }) => T): T { return f(b.v); } }
class C extends A<number> { override m<T>(b: Box<{ a: number }>, f: (x: { a: number }) => T): T { return f({ a: b.v.a + this.k }); } }
for (const x of [new A(1), new C(3)]) console.log(x.m(new Box({ a: 5 }), y => `${y.a}`));
//= 5
//= 8

//# alone an initializer passes on a closure that uses its variable
function hold(f: () => number): number { return f(); }
const x: number = hold(() => x);
console.log(x);
//^ trap NullDeref: main.ts:2:30: 'x' is read before its declaration has run (FirstValue)

//# optional chain, an absent receiver skips every index
let n = 0;
const xs: number[][] | undefined = [1].length > 1 ? [[1]] : undefined;
console.log(xs?.[n++]?.[n++], n);
//= undefined 0

//# level 3 NonNullable elements at the call
function present<T>(xs: T[]): NonNullable<T>[] { const o: NonNullable<T>[] = []; for (const x of xs) if (x != null) o.push(x); return o; }
const ns: number[] = present([1, undefined]);
console.log(ns[0] + 1, ns.length);
//= 2 1

//# level 4 Writing a wider instance through an alias must preserve the original field type
class Animal { name = "a"; }
class Dog extends Animal { age = 1; }
class Cell<T> { constructor(public v: T) {} }
const c = new Cell(new Dog());
const d: Cell<Animal> = c;
d.v = new Animal(); console.log(c.v.age);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Cell<Dog>' and the destination is 'Cell<Animal>' at 'v'. Write through the original type or make a separate copy.

//# a static field and a default type
class C<T = string> { static n = 0; constructor(readonly v: T) { C.n++; } }
const c: C = new C("a");
new C(1);
console.log(C.n, c.v.length);
//= 2 1

//# level 3 objects of a generic array literal are shared
function get<T>(v: T) { return [{ v }]; }
const xs = get(1);
const ys: { v: number }[] = xs;
xs[0].v = 2;
console.log(ys[0].v, xs === ys);
//= 2 true

//# A member of a type parameter's type is read from a union of object types.
function pick<T>(k: boolean, t: T): T { const r = k ? { a: 1, t } : { b: 1, t }; return r.t; }
function size<T extends string>(k: boolean, t: T): number { const r = k ? { a: 1, t } : { b: 1, t }; return r.t.length; }
function next<T extends number>(k: boolean, t: T): number { const r = k ? { a: 1, t } : { b: 1, t }; const { t: u } = r; return u + 1; }
console.log(pick(true, 3), pick(false, "x"), size(true, "abc"), size(false, "x"), next(true, 1), next(false, 2));
//= 3 x 3 1 2 3

//# an object literal is an argument where a member's type parameter is a readonly collection or a dictionary beside it is open
function read<T>(o: { f: T }): T { return o.f; }
class Box<T> { constructor(public v: T) {} }
function either<T>(o: { r: Record<string, T | undefined>; b: Box<T> }): T { return o.r["a"] ?? o.b.v; }
const m = new Map<string, number>([["a", 1]]), s = new Set<string>(["b"]);
const r: Record<string, number | undefined> = { a: 5 };
console.log(read<ReadonlyMap<string, number>>({ f: m }).size, read<ReadonlySet<string>>({ f: s }).has("b"));
console.log(either({ r, b: new Box(1) }), either({ r: {}, b: new Box("w") }));
//= 1 true
//= 5 w

//# level 4 A map constructed without an inferred item type requires an annotation
function read<T>(o: { f: T }): T { return o.f; }
const o: { f: Map<string, number> } = { f: new Map() };
read<ReadonlyMap<string, number>>(o);
//! Constructing an object with an inferred `any` type is not in Caldril at level 4. The source type is 'Map<any, any>' and the destination is 'Map<string, number>'. Supply explicit type arguments to the constructor.

//# level 4 Explicit type arguments make a map readable through a readonly view
function read<T>(o: { f: T }): T { return o.f; }
const o: { f: Map<string, number> } = { f: new Map<string, number>() };
console.log(read<ReadonlyMap<string, number>>(o).size);
//= 0

//# a string, an array and an object are arguments for `{ length: number }`, and `x.length` gives the length of each
class Rope { constructor(readonly length: number) {} }
const size = <T extends { length: number }>(x: T): number => x.length;
function longest<T extends { readonly length: number }>(a: T, b: T): T { return a.length >= b.length ? a : b; }
function both<U extends { readonly length: number }>(a: U, b?: U): number { return longest(a, a).length + (b?.length ?? 100); }
const words: readonly string[] = ["x"];
console.log(longest("ab", "abc"), longest([1, 2], [3]).join(), longest(new Rope(4), new Rope(5)).length, size({ length: 7 }));
console.log(both("abé"), both([1, 2], [3]), both(words), both({ length: 7, k: "k" }));
class Meter<T extends { readonly length: number }> { constructor(readonly all: T[]) {} total(): number { return this.all.reduce((sum, x) => sum + x.length, 0); } }
console.log(new Meter(["a", "bc"]).total(), new Meter([[1], [2, 3]]).total());
const either = (u: string | number[]) => both(u);
console.log(either("abc"), either([1]));
//= abc 1,2 5 7
//= 103 3 101 107
//= 3 3
//= 103 101

//# level 4 A structural parameter cannot write the length of an array argument
function clear<T extends { length: number }>(x: T): void { x.length = 0; }
clear([1]);
//! = Caldril cannot yet compile a write to an array or string length through a structural parameter. Give the parameter an array type or use a readonly length and return a new value.

//# level 4 A structural parameter can read the length of an array argument
function lengthOf<T extends { length: number }>(x: T): number { return x.length; }
console.log(lengthOf([1]));
//= 1

//# level 3 a copy of a variable that a call has cleared
function cleared<T>(a: T, other: T) {
  let x: T | undefined = a;
  const clear = () => { x = undefined; };
  clear();
  const y = x;
  return [y === undefined, y ?? other];
}
console.log(cleared("a", "b")[0], cleared("a", "b")[1], cleared(1, 2)[1]);
//= true b 2

//# a member of a type parameter's type is read from either literal of a join
function pack<T>(k: boolean, t: T): T { const r = k ? { a: 1, t } : { b: 1, t }; return r.t; }
console.log(pack(true, "x"), pack(false, 4));
//= x 4

//# generic functions as values together with a comparison, an async method for a void one and a static generator
function eq<T>(x: T): boolean { return x === 1; }
const same: (x: number) => boolean = eq;
const given = eq<number>;
class S { static *twice<T>(x: T): Generator<T> { yield x; yield x; } }
const twice: <T>(x: T) => Generator<T> = S.twice;
const f: <T>(v: T) => T = v => v;
const o: { on: (x: number) => void } = { async on(x) { console.log(x); } };
o.on(f(4));
console.log(same === eq, given === same, same(1), [1, 2].filter(eq).length, [...twice(5)].join());
//= 4
//= true true true 1 5,5

//# level 3 a value that a test narrowed is still a T
class P { a = 1; }
function keep<T>(x: T, all: T[]): T {
    if (typeof x === "number") { all.push(x); return x; }
    if (x instanceof P) return x;
    if (typeof x === "object" && x !== null && "n" in x) { const y: T = x; console.log(x.n); return y; }
    return typeof x === "string" ? x : x;
}
const all: unknown[] = []; console.log(keep<unknown>(3, all), all.length, keep(new P(), []).a, keep({ n: 1 }, []).n, keep("s", []), keep(null, []));
function part<T extends { a: number } | { b: string }>(x: T): T { if ("a" in x) { const y: T = x; console.log(x.a); return y; } const xs: T[] = [x]; return xs[0]!; }
console.log("a" in part({ a: 1 }), "b" in part({ b: "s" }));
//= 1
//= 3 1 1 1 s null
//= 1
//= true true

//# level 3 a value of a K extends T is a T, and a guard makes a K of a T
function put<T, K extends T>(x: T, k: K): T { let y: T = x; y = k; const xs: T[] = [x]; xs.push(k); return xs.length > 5 ? x : y; }
console.log(put<string | number, string>(1, "a"), put<number | undefined, number>(undefined, 3));
class A { a = 1; } class B extends A { b = 2; }
function split<T, K extends T>(xs: readonly T[], is: (x: T) => x is K): [K[], T[]] { const yes: K[] = [], no: T[] = []; for (const x of xs) { if (is(x)) yes.push(x); else no.push(x); } return [yes, no]; }
const [yes, no] = split([new A(), new B()], (x): x is B => x instanceof B); console.log(yes[0]!.b, no.length);
interface N { a: number } interface M extends N { b: number }
function via<T, K extends T>(x: T, k: K): T { return put<T, K>(x, k); }
class Q { a = 9; }
class Two<T, K extends T> { v: T; constructor(t: T, k: K) { this.v = k; } }
console.log(via<N, M>({ a: 1 }, { a: 2, b: 3 }).a, new Two<N, Q>({ a: 1 }, new Q()).v.a);
//= a 3
//= 2 1
//= 2 9

//# level 4 A type parameter can be returned through its readonly constraint
function put<T, K extends T>(x: T, k: K): T { return k; }
console.log(put<readonly (number | string)[], number[]>(["a"], [1]).length);
//= 1

//# the length of a T whose constraint names it, for a string and an array too
function longest<T extends { length: number }>(a: T, b: T): T { return a.length >= b.length ? a : b; }
console.log(longest("ab", "c"), longest([1], [2, 3]).join(), longest({ length: 1 }, { length: 4 }).length, longest<string | number[]>("abc", [1]));
class Stack<T extends { readonly length: number }> { items: T[] = []; last: T | null = null; push(x: T): number { this.items.push(x); this.last = x; let n = this.last.length; for (const i of this.items) n += i.length; return n; } }
class Words extends Stack<string> { constructor() { super(); this.push("ab"); } }
const by = <T extends { length: number }>(a: T, b: T): number => a.length - b.length;
console.log(new Stack<number[]>().push([1]), new Words().push("xyz"), by("a", "bb"), ["a", "bc"].map(longer).join());
function longer<T extends { length: number }>(x: T): number { return x.length + 1; }
//= ab 2,3 4 abc
//= 2 8 -1 2,3

//# level 4 A structural view can read an array length
function held<T extends { length: number }>(x: T): number { const l: { length: number } = x; return l.length; }
console.log(held([1]));
//= 1

//# a method that asks nothing of its type argument stands for one that does
interface M { pick<T extends { a: number }>(x: T): T }
class P implements M { n = 4; pick<T>(x: T): T { this.n++; return x; } }
function use(m: M): number { return m.pick({ a: 3, b: 1 }).a; }
const p = new P(); console.log(use(p), p.n, use({ pick: <T>(x: T) => x }), use({ pick<T>(x: T): T { return x; } }));
//= 3 5 3 3

//# a method that asks less of its type argument than the interface, but something
interface M { pick<T extends { a: number; b: number }>(x: T): T }
const o: M = { pick<T extends { a: number }>(x: T): T { console.log(x.a); return x; } };
console.log(o.pick({ a: 1, b: 2 }).b);
//= 1
//= 2

//# level 3 a generic overload in a block and an empty array with no later writes
function outer(): number { function pick<T>(x: T): T; function pick<T>(x: T[]): T[]; function pick<T>(x: T | T[]): T | T[] { return x; } return pick(1); } console.log(outer());
const e = []; console.log(e.length);
//= 1
//= 0

//# a generic callback whose rest parameter takes the index and the array
function f<T>(x: T, ...r: unknown[]): number { return r.length; }
const g = f; console.log(["a", "b"].map(f).join(), ["a"].map(g).join(), g(1, 2, 3));
//= 2,2 2 2

//# an arrow function that its place makes generic gives the containers that the type of the place says
type Join = <A, B>(as: A[], bs: B[]) => (A | B)[];
const f: <A, B>(a: A, b: B) => [B, A] = (a, b) => [b, a];
const o: { join: Join } = { join: (as, bs) => [...as, ...bs] };
class C<T> { constructor(readonly t: T) {} pair: <U>(u: U) => [T, U] = u => [this.t, u]; }
function use(join: Join): string { return join(["q"], [true]).join(); }
console.log(f(1, "x").join(), f("q", true)[0], o.join([1], ["b"]).join(), use(o.join), use((a, b) => [...b, ...a]));
console.log(new C(1).pair("x").join(), new C("q").pair(2)[1] + 1);
//= x,1 true 1,b q,true true,q
//= 1,x 3

//# a generic function is a value although its body makes a container that its signature does not say
function pairs<T>(xs: T[]): number { let n = 0; for (const [i, x] of xs.entries()) { n += i; console.log(i, x); } return n; }
function keys<T>(xs: T[]): T[] { const m = new Map<T, T[]>(); for (const x of xs) m.set(x, [x]); return [...m.keys()]; }
const g = pairs, k = keys;
console.log(g(["a", "b"]), g([5]), k(["a", "b", "a"]).join(), k([1, 2, 1]).map(x => x + 1).join());
//= 0 a
//= 1 b
//= 0 5
//= 1 0 a,b 2,3

//# level 2 Refused for exposing a class accessor as a data property — an interface that gives itself again together with a stored function, a symbol, an async generator and a guard
interface Seq<T> { map<U>(f: (x: T) => U): Seq<U>; first(): T; readonly length: number }
class List<T> implements Seq<T> {
  constructor(private readonly xs: T[]) {}
  map<U>(f: (x: T) => U): Seq<U> { return new List(this.xs.map(f)); }
  first(): T { return this.xs[0]!; }
  get length(): number { return this.xs.length; }
  async *[Symbol.asyncIterator](): AsyncGenerator<T> { for (const x of this.xs) yield x; }
}
function member<E extends N>(e: E): number { const { n } = e; return n; }
const read = member;
function size<T extends { readonly length: number }>(x: T): number { return x.length; }
interface N { n: number }
const s: Seq<N> = new List<N>([{ n: 1 }, { n: 2 }]);
const one: N = { n: 1 };
console.log(s.map(x => x.n + 1).map(n => [n]).first().length, read(one), member(s.first()), size(s), size("abc"), [s, s.map(x => x)].map(size).join());
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'List<U>' and the destination is 'Seq<U>' at 'length'. Declare the accessor in the exposed type.
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'List<N>' and the destination is 'Seq<N>' at 'length'. Declare the accessor in the exposed type.

//# level 3 A value of a type parameter that a test of a member narrowed is still one: it is passed on, kept, read and copied
class C { n = 5; }
function read<T extends object>(x: T): string { if ("n" in x) { const n = x.n; return "has " + (typeof n === "number" ? n + 1 : typeof n); } return "none"; }
const o: { n?: number; k: number } = { k: 1 };
console.log(read({ n: 1 }), read({ m: 1 }), read(new C()), read({ n: "s" }), read({ n: undefined }), read(o));
o.n = 2; console.log(read(o));
function copy<T extends object>(x: T): T { if ("n" in x) { const c: T = { ...x }; return c; } return x; }
console.log(copy({ n: 1, z: 2 }), copy({ z: 1 }));
function pass<T extends object>(x: T, f: (x: T) => number): number { return "n" in x ? f(x) : 0; }
console.log(pass({ n: 4 }, v => v.n), pass({ q: 4 }, v => v.q));
function hold<T extends object>(x: T): T | null { if ("n" in x) { const list: T[] = [x]; return list[0]!; } return null; }
console.log(hold({ n: 1 }), hold({ k: 1 }));
//= has 2 none has 6 has string has undefined none
//= has 3
//= { n: 1, z: 2 } { z: 1 }
//= 4 0
//= { n: 1 } null

//# a copy of it at a type of its own does not say how it holds the tested member, and is refused
function f<T extends object>(x: T): number { if ("n" in x) { const c = { ...x, z: 1 }; return c.z; } return 0; }
console.log(f({ n: 1 }));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 A generic instance can be used as a map key
class Key<T> { constructor(readonly name: string) {} }
const seen = new Map<Key<unknown>, number>();
seen.set(new Key<string>("a"), 1);
console.log(seen.size);
//= 1

//# level 4 A spread argument preserves its generic instances
class Key<T> { constructor(readonly name: string) {} }
const names: Key<string>[] = [new Key<string>("a")], all: Key<unknown>[] = [];
all.push(...names);
console.log(all.length);
//= 1

//# level 3 a value of a type parameter or another type of the union is read, tested and passed as an object type that each of them is
interface Action { readonly type: string }
type Step = { readonly type: "undo"; readonly at: number } | { readonly type: "redo" };
function isStep(action: Action): action is Step { return action.type === "undo" || action.type === "redo"; }
class Undo<A extends Action> {
    readonly seen: string[] = [];
    constructor(private readonly next: (action: A) => string) {}
    run(action: A | Step): string { this.seen.push(action.type); note(action); return isStep(action) ? "step " + action.type : this.next(action); }
    all(actions: readonly (A | Step)[]): string { return actions.map(action => action.type).join() + actions.filter(action => action.type !== "undo").length; }
}
function note(action: Action): void { console.log(action.type); }
class Added { type = "added"; n = 1; }
const undo = new Undo<Added | { readonly type: "clear" }>(action => action instanceof Added ? action.type + action.n : "cleared");
console.log(undo.run({ type: "undo", at: 1 }), undo.run(new Added()), undo.run({ type: "clear" }), undo.seen.join());
console.log(undo.all([{ type: "redo" }, new Added(), { type: "undo", at: 2 }]));
//= undo
//= added
//= clear
//= step undo added1 cleared undo,added,clear
//= redo,added,undo2

//# a branch whose writable member has a narrower type than its place gives is refused as it is without the other branch
type Result<T> = { ok: true; value: T } | { ok: false; reason: string };
interface Field<T> { parse(raw: string | undefined): Result<T> }
function optional<T>(field: Field<T>): Field<T | undefined> {
    return { parse: raw => (raw === undefined ? { ok: true, value: undefined } : field.parse(raw)) };
}
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is '{ ok: true; value: undefined; }' and the destination is '{ ok: true; value: T | undefined; }' at 'value'. Expose a readonly view or copy the fields.

//# a type argument for `T extends A` is stored as the member that takes it where A is a union
type Act = { type: "add"; readonly n: number | string } | { type: "clear"; readonly at?: string };
class Store<A extends { readonly type: string }> {
    readonly seen: A[] = [];
    constructor(private readonly run: (action: A) => void) {}
    dispatch<T extends A>(action: T): T { this.seen.push(action); this.run(action); return action; }
    twice<T extends A>(action: T): string { return this.dispatch(action).type + this.dispatch(action).type; }
}
const store = new Store<Act>(action => { console.log(action.type === "add" ? action.n : action.at ?? "-"); });
const { n } = store.dispatch({ type: "add", n: 1 });
store.dispatch({ type: "clear", at: "noon" });
console.log(n + 1, store.twice({ type: "clear" }), store.seen.map(action => action.type === "add" ? action.n : action.type).join());
//= 1
//= noon
//= -
//= -
//= 2 clearclear 1,clear,clear,clear

//# a function gives what a test leaves of a T | undefined
interface Schema<T> { readonly check: (value: unknown) => T | undefined }
function same<T>(m: () => T | undefined): () => T | undefined { return () => { const r = m(); return r !== undefined ? r : undefined; }; }
function some<T>(m: () => T | null): () => T | null { const f = () => { const r = m(); if (r !== null) return r; return null; }; return f; }
function union<T>(members: readonly Schema<T>[]): Schema<T> { return { check: v => { for (const m of members) { const r = m.check(v); if (r !== undefined) return r; } return undefined; } }; }
const num: Schema<number> = { check: v => typeof v === "number" ? v : undefined }, str: Schema<string> = { check: v => typeof v === "string" ? v : undefined };
const any = union<number | string>([num, str, num]);
console.log(same(() => 1)(), same<number>(() => undefined)(), some(() => "a")(), some<string>(() => null)(), any.check(1), any.check("b"), any.check(true));
//= 1 undefined a null 1 b undefined

//# level 4 An overload can accept a tuple through a readonly array implementation
interface Box<T> { readonly get: () => T }
function size<A, B>(boxes: readonly [Box<A>, Box<B>]): number;
function size(boxes: readonly Box<unknown>[]): number { return boxes.length; }
console.log(size([{ get: () => 1 }, { get: () => "s" }]));
//= 2

//# level 3 Copies of one {} by many generic spreads
const none = {};
function withA<T extends object>(x: T): T & { a: number } { return { ...x, a: 1 }; }
function withB<T extends object>(x: T): T & { b: number } { return { ...x, b: 1 }; }
function withC<T extends object>(x: T): T & { c: number } { return { ...x, c: 1 }; }
function withD<T extends object>(x: T): T & { d: number } { return { ...x, d: 1 }; }
function withE<T extends object>(x: T): T & { e: number } { return { ...x, e: 1 }; }
function withF<T extends object>(x: T): T & { f: number } { return { ...x, f: 1 }; }
console.log(withA(none).a, withB(none).b, withC(none).c, withD(none).d, withE(none).e, withF(none).f);
console.log(withB(withA(none)), withF(withE(withD(withC(withB(withA(none)))))));
const some: {} = withA(none);
console.log(withB(some).b);
//= 1 1 1 1 1 1
//= { a: 1, b: 1 } { a: 1, b: 1, c: 1, d: 1, e: 1, f: 1 }
//= 1

//# level 3 Each spread retains the original field through successive additions.
function withA<T extends object>(x: T): T & { a: number } { return { ...x, a: 1 }; }
function withB<T extends object>(x: T): T & { b: number } { return { ...x, b: 1 }; }
function withC<T extends object>(x: T): T & { c: number } { return { ...x, c: 1 }; }
function withD<T extends object>(x: T): T & { d: number } { return { ...x, d: 1 }; }
function withE<T extends object>(x: T): T & { e: number } { return { ...x, e: 1 }; }
function withF<T extends object>(x: T): T & { f: number } { return { ...x, f: 1 }; }
function withG<T extends object>(x: T): T & { g: number } { return { ...x, g: 1 }; }
function withH<T extends object>(x: T): T & { h: number } { return { ...x, h: 1 }; }
function withI<T extends object>(x: T): T & { i: number } { return { ...x, i: 1 }; }
function withJ<T extends object>(x: T): T & { j: number } { return { ...x, j: 1 }; }
function withK<T extends object>(x: T): T & { k: number } { return { ...x, k: 1 }; }
function withL<T extends object>(x: T): T & { l: number } { return { ...x, l: 1 }; }
let some: { n: number } = { n: 4 };
some = withA(some);
some = withB(some);
some = withC(some);
some = withD(some);
some = withE(some);
some = withF(some);
some = withG(some);
some = withH(some);
some = withI(some);
some = withJ(some);
some = withK(some);
some = withL(some);
console.log(some.n);
//= 4

//# level 3 A copy of an object given at a type with some of its members
function tagged<T extends object>(x: T): T & { tag: string } { return { ...x, tag: "t" }; }
const point = { x: 1, y: 2 };
const across: { x: number } = point;
const both = tagged(across);
console.log(both.x, both.tag);
const all: object = both;
console.log("y" in all);
//= 1 t
//= true

//# level 3 a closure made before the declaration of a variable it uses, kept and run after it
function build<T>(make: (self: () => T) => T): T { const value: T = make(() => value); return value; }
console.log(build<{ name: string; self: () => string }>((self) => ({ name: "root", self: () => self().name })).self());
function demo(): string {
  const actions = new Map<string, () => string>();
  actions.set("show", () => `<${label}>`);
  const label = "ready";
  return actions.get("show")!();
}
console.log(demo());
function names(): void {
  const g = (): number => a + b;
  const [a] = [1];
  const { b } = { b: 2 };
  let i = 0;
  const steps = [() => { i++; k += 1; }];
  let k = 5;
  steps[0]!();
  const late = [(): number | undefined => u];
  let u: number | undefined;
  console.log(g(), i, k, late[0]!());
  u = 2;
  console.log(late[0]!());
}
names();
switch (1 as number) { case 1: const g = (): number => x; const x: number = 1; console.log(g()); }
const made: (() => string)[] = [];
for (let i = 0; i < 3; i++) { made.push(() => label); const label = `n${i}`; }
console.log(made.map(f => f()).join());
function* steps(): Generator<number> { const later = [() => end]; yield 1; const end = 9; yield later[0]!(); }
console.log([...steps()].join());
function pair<T>(x: T): T { const read = [() => kept]; const kept: T = x; return read[0]!(); }
console.log(pair(3), pair("s"));
function deep(): number { const outer = [() => () => { const inner = () => n; return inner(); }]; let n = 1; n = 4; return outer[0]!()(); }
console.log(deep());
//= root
//= <ready>
//= 3 1 6 undefined
//= 2
//= 1
//= n0,n1,n2
//= 1,9
//= 3 s
//= 4

//# alone a write before the declaration of the variable
function early(): number { const set = [() => { x = 2; }]; set[0]!(); let x = 1; return x; }
early();
//^ trap NullDeref: main.ts:1:49: FirstValue before declaration of x

//# alone a T that its own initializer reads
function build<T>(make: (self: () => T) => T): T { const value: T = make(() => value); return value; }
build<number>(get => get());
//^ trap NullDeref: main.ts:1:80: FirstValue before declaration of value

//# A stored function reads fewer members than the type that it is held at gives
type Key = <T extends { id: number; name: string }>(item: T) => string;
function key<T extends { id: number }>(item: T): string { return `#${item.id}`; }
const show: Key = key;
class User { id = 1; name = "u"; }
console.log(show({ id: 7, name: "Ann" }), show(new User()), show({ id: 8, name: "B", more: [1] }), show === key);
interface Store { put<T extends { id: number; name: string }>(item: T): T }
class Memory { seen: number[] = []; put<T extends { id: number }>(item: T): T { this.seen.push(item.id); return item; } }
const memory = new Memory();
const store: Store = memory;
console.log(store.put({ id: 3, name: "x" }).name, store.put({ id: 4, name: "y", more: 1 }).more, memory.seen.join());
//= #7 #1 #8 true
//= x 1 3,4

//# level 4 A stored generic function may read a subset of nested members
type Wide = <T extends { a: { b: number; c: string } }>(x: T) => number;
function deep<T extends { a: { b: number } }>(x: T): number { return x.a.b; }
const wide: Wide = deep;
console.log(wide({ a: { b: 2, c: "c" } }));
//= 2

//# Stored functions over a length take strings and arrays
type Check = <T extends { readonly length: number }>(value: T) => boolean;
function notEmpty<T extends { readonly length: number }>(value: T): boolean { return value.length > 0; }
const checks = { notEmpty };
const all: Check[] = [notEmpty, x => x.length < 3];
console.log(checks.notEmpty("abc"), checks.notEmpty([1, 2]), checks.notEmpty(""), checks.notEmpty({ length: 3 }));
console.log(all.map(check => check("abcd")).join(), all.every(check => check([1])));
//= true true false true
//= true,false true

//# level 4 A stored generic function may destructure the length of a string
const size: <T extends { readonly length: number }>(value: T) => number = x => { const { length } = x; return length; };
size("abc");
console.log(size("abc"));
//= 3

//# A generic function or a primitive
type Render = <T>(items: T[]) => string;
function shown(label: Render | string): string { return typeof label === "string" ? label : `${label([1, 2])} ${label(["a"])}`; }
console.log(shown("none"), shown(items => `${items.length} items`));
type Same = <T>(x: T) => T;
const id = <T>(x: T): T => x;
interface Options { render?: Same | string | number }
function render({ render }: Options): string { return typeof render === "function" ? render("made") : `${render ?? "nothing"}`; }
console.log(render({}), render({ render: "text" }), render({ render: 4 }), render({ render: id }));
let held: Same | string = "s";
console.log(typeof held);
held = id;
console.log(typeof held, held === id, held(3));
//= none 2 items 1 items
//= nothing text 4 made
//= string
//= function true 3

//# level 4 A type test distinguishes a generic function from an array
type Same = <T>(x: T) => T;
function pick(x: Same | number[]): number { return typeof x === "function" ? x(1) : 0; }
console.log(pick(x => x), pick([]));
//= 1 0

//# level 3 A stored generic function that always gives a T, where the type gives T | undefined
interface Finder { find<T>(items: T[]): T | undefined }
class Strict { find<T>(items: T[]): T { if (items.length === 0) throw new Error("empty"); return items[0]!; } }
class Second { find<T>(items: T[]): T | undefined { return items.at(1); } }
const finder: Finder = new Strict();
console.log(finder.find([4, 5]), finder.find(["a"]), finder.find([true]), finder.find([{ a: 1 }])?.a, finder.find<number | string>([2]), finder.find<number | undefined>([3]));
for (const each of [new Second(), finder]) console.log(each.find([4, 5]), each.find([false, true]), each.find(["a"]));
type Find = <T>(items: T[]) => T | undefined;
function strict<T>(items: T[]): T { return items[0]!; }
const last = <T>(items: T[]): T | undefined => items[items.length - 1];
const held: Find = strict;
function through<U>(find: Find, rows: U[][]): (U | undefined)[] { return rows.map(find); }
console.log(held === strict, [[1, 2], [3]].map(held).join(), through(strict, [[1, 2], [3]]).join(), through(last, [[1, 2]]).join(), through(held, [["s"]]).join());
//= 4 a true 1 2 3
//= 5 true undefined
//= 4 false a
//= true 1,3 1,3 2 s

//# a stored generic function that sorts text beside one that is called with numbers
const a = <T>(xs: T[]): number => xs.length; const b = <T extends string>(xs: T[]): T[] => xs.sort(); const c = <T extends string>(xs: T[]): T[] => xs.toSorted();
console.log(a([1]), b<string>(["b", "a"]).join(), c<string>(["d", "c"]).join());
//= 1 a,b c,d

//# level 3 a const arrow keeps the elements of an array of a wider object type
const keepAll = <T extends readonly { keptBy: number }[]>(xs: T): T[number][] => { const l: T[number][] = []; for (const x of xs) l.push(x); return l; };
const kept = keepAll([{ keptBy: 1, arrow: "a" }]);
console.log(kept[0]!.arrow, keepAll([{ keptBy: 1 }]).length);
//= a 1

//# level 3 a method of an object literal and a function of a block keep such elements too
const keeper = { keep<T extends readonly { heldIn: number }[]>(xs: T): T[number][] { const l: T[number][] = []; for (const x of xs) l.push(x); return l; } };
{
  function keepHere<T extends readonly { blockOf: number }[]>(xs: T): T[number][] { const l: T[number][] = []; for (const x of xs) l.push(x); return l; }
  console.log(keeper.keep([{ heldIn: 1, method: "m" }])[0]!.method, keepHere([{ blockOf: 1, block: true }])[0]!.block);
}
//= m true

//# level 3 a const arrow inside a generic function keeps the caller's elements, and calls their methods
type Tagged = readonly { tagOf(): string }[];
function outerKeep<T extends Tagged>(xs: T): T[number][] {
  const inner = <U extends Tagged>(ys: U): U[number][] => { const l: U[number][] = []; for (const y of ys) l.push(y); return l; };
  return inner(xs);
}
class Tag { constructor(readonly text: string) {} tagOf(): string { return this.text; } }
console.log(outerKeep([new Tag("x")])[0]!.text, outerKeep([{ tagOf: () => "f", more: 7 }])[0]!.more, outerKeep([new Tag("y")])[0]!.tagOf());
//= x 7 y

//# level 3 a const arrow keeps elements that may be absent, or of a union
const present = <T extends readonly ({ orNull: number } | null)[]>(xs: T): T[number][] => { const l: T[number][] = []; for (const x of xs) if (x !== null && x.orNull > 0) l.push(x); return l; };
const objects = <T extends readonly ({ orNumber: number } | number)[]>(xs: T): T[number][] => { const l: T[number][] = []; for (const x of xs) if (typeof x !== "number" && x.orNumber > 0) l.push(x); return l; };
console.log(present([{ orNull: 1, s: "a" }, null])[0]!.s, objects([{ orNumber: 1, s: "b" }])[0]!.s, objects([5]).length);
//= a b 0

//# level 4 A generic sum can read readonly fields on present elements
class Fixed { constructor(readonly fixedId: number) {} }
function sum<T extends readonly ({ fixedId: number } | null)[]>(xs: T): number { let n = 0; for (const x of xs) n += x?.fixedId ?? 0; return n; }
sum([new Fixed(3)]);
console.log(sum([new Fixed(3), null]));
//= 3

//# a value of a type parameter compared with a primitive value
function isOne<T>(x: T): boolean { return x === 1; }
function notA<T>(x: T): boolean { return "a" !== x; }
function eq<T>(x: T, y: string | number | null): boolean { return x === y; }
function which<T>(x: T): string {
  switch (x) { case 1: return "one"; case "a": return "a"; case true: return "true"; default: return "?"; }
}
console.log(isOne(1), isOne("1"), isOne(true), isOne(null), isOne([1]), notA("a"), notA(1));
console.log(eq(1, 1), eq("a", "a"), eq(null, null), eq(undefined, null), eq(NaN, NaN), eq(-0, 0), eq(1, "1"));
console.log(which(1), which("a"), which(true), which(false), which(null));
//= true false false false false false true
//= true true true false false true false
//= one a true ? ?

//# level 3 a guard for a member of a union that is written again, or for a type that extends one, given to a generic function
type C = { t: "c"; r: number }; type D = { t: "s"; w: number }; interface Big { t: "c"; r: number; z?: string }
function pick<T, S extends T>(xs: readonly T[], test: (x: T) => x is S): S[] { const a: S[] = []; for (const x of xs) if (test(x)) a.push(x); return a; }
function split<T, S extends T>(xs: readonly T[], test: (x: T) => x is S): { yes: S[]; no: T[] } { const yes: S[] = [], no: T[] = []; for (const x of xs) if (test(x)) yes.push(x); else no.push(x); return { yes, no }; }
function first<T, S extends T>(xs: readonly T[], test: (x: T) => x is S): S | undefined { for (const x of xs) if (test(x)) return x; return undefined; }
function both<T, S extends T>(xs: T[], x: S): T[] { xs.push(x); return xs; }
const l: (C | D)[] = [{ t: "c", r: 1 }, { t: "s", w: 2 }];
const isBig = (s: C | D): s is Big => s.t === "c";
console.log(pick(l, isBig)[0].r, first(l, isBig)?.z, split(l, isBig).no.length);
const b: Big = { t: "c", r: 5, z: "z" }; const all = both(l, b); const last = all[2]; console.log(last.t === "c" ? last.r : -1, all.filter(isBig).map(x => x.z ?? "-"));
class K { readonly t = "c"; r = 8; } class L { readonly t = "s"; w = 9; own(): number { return this.w; } }
type RC = { readonly t: "c"; r: number }; type RD = { readonly t: "s"; w: number }; const m: (RC | RD)[] = []; both(m, new K()); both(m, new L()); console.log(m.map(x => x.t === "c" ? x.r : x.w));
//= 1 undefined 1
//= 5 ["-", "z"]
//= [8, 9]

//# level 3 a type guard given to a library method, of a type written in the guard
type Shape = { t: "c"; r: number } | { t: "s"; w: number };
const l: Shape[] = [{ t: "c", r: 1 }, { t: "s", w: 2 }];
console.log(l.filter((s): s is { t: "c"; r: number } => s.t === "c").map(x => x.r), l.find((s): s is Shape & { r: number } => s.t === "c")?.r);
interface Big { t: "c"; r: number; z?: string } const isBig = (s: Shape, least?: number): s is Big => s.t === "c" && s.r > (least ?? -1);
console.log(l.filter(s => isBig(s)).length, l.find(s => isBig(s, 5)) === undefined, l.findLast((s): s is Big => isBig(s))?.z);
const parts: (string | string[])[] = ["a", ["b", "c"]]; console.log(parts.filter((x): x is string[] => Array.isArray(x))[0].length, parts.filter(x => typeof x === "string"));
//= [1] 1
//= 1 true undefined
//= 2 ["a"]

//# a generic function that only reads a member takes objects with a literal type for it
type Kind = { k: "a"; n: 1 } | { k: "b"; n: 2 };
const kinds: Kind[] = [{ k: "a", n: 1 }, { k: "b", n: 2 }];
const tag = <X extends { k: string }>(x: X) => x.k;
const via = <Y extends { k: string; n: number }>(y: Y) => tag(y) + y.n;
console.log(kinds.map(x => via(x)).join());
//= a1,b2

//# level 4 A wider generic constraint cannot change a literal field
function put<X extends { k: string }>(x: X) { x.k = "z"; }
function lend<Y extends { k: string }>(y: Y) { put(y); }
const held: { k: "a" } = { k: "a" };
lend(held);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The slot holds '"a"'. The value '"z"' fits only in what the type parameter asks for, where it can be written. Write through the original type or make a separate copy.

//# the same with one signature
interface Source { get<F>(key: string, fallback?: F): string | F | undefined; }
class Environment { get<F>(key: string, fallback?: F): string | F | undefined { return key === "home" ? "/root" : fallback; } }
const source: Source = new Environment(); console.log(source.get("home"), source.get("port", 80), source.get("x"));
//= /root 80 undefined

//# level 3 a readonly array given for a type parameter keeps its elements where the program says that it is present
const v: readonly (number | undefined)[] = [2, 1] as number[];
function first<X>(l: X[]): X { return l[0]!; }
function get<X>(m: Map<string, X>): X { return m.get("a")!; }
function present<X>(x: X | undefined): X { return x!; }
class Stack<T> { #l: T[] = []; push(x: T): void { this.#l.push(x); } pop(): T { return this.#l.pop()!; } }
const s = new Stack<readonly (number | undefined)[]>(); s.push(v);
console.log(first([v]), get(new Map([["a", v]]))[1], present(v).length, s.pop()[0]);
//= [2, 1] 1 2 2

//# level 3 an arrow of a block that takes an array of objects is held under another name
function make(): number {
  const own = <T extends readonly { idOf: number }[]>(items: T): number => items[0]!.idOf;
  const other = own;
  return other([{ idOf: 3, more: 1 }]) + own([{ idOf: 4 }]);
}
console.log(make());
//= 7

//# an object that `instanceof` finds to be of the class given is a T
class Circle { constructor(readonly radius: number) {} }
function ofType<T extends object>(items: readonly object[], kind: new (size: number) => T): T[] {
  const found: T[] = [];
  for (const item of items) if (item instanceof kind) found.push(item);
  return found;
}
console.log(ofType([new Circle(2)], Circle).length);
//= 1

//# level 3 alone a T that is tested for a member of its constraint's union is still a T
function part<T extends { a: number } | { b: string }>(x: T): T { if ("a" in x) { const y: T = x; console.log(x.a); return y; } const xs: T[] = [x]; return xs[0]!; }
console.log("a" in part({ a: 1 }), "b" in part({ b: "s" }));
function name<T>(x: T): string { if (typeof x === "object" && x !== null && "n" in x) { const y: T = x; const { n } = x; return typeof n + (y === x); } return "none"; }
class N { n = "s"; } class M { m = 1; }
console.log(name({ n: 1 }), name(new N()), name(new M()), name(4));
//= 1
//= true true
//= numbertrue stringtrue none none

//# level 3 A static method that generic code reads through a derived class, with `this` in its body
// spec: CMP-HIL-014(1)
class Base {
  static tag = "base";
  static label<T>(x: T): string { return `${this.tag} ${typeof x}`; }
  static reader<U>(): (x: U) => string { return this.label; }
}
class Derived extends Base { static override tag = "derived"; }
try { Base.reader<number>()(1); } catch (e) { console.log(e instanceof TypeError); }
try { Derived.reader<number>()(1); } catch (e) { console.log(e instanceof TypeError); }
try { Derived.reader<string>()("a"); } catch (e) { console.log(e instanceof TypeError); }
console.log(Base.label(1), Derived.label(1), Derived.label("a"));
console.log(Base.reader<number>() === Base.reader<number>(), Derived.reader<number>() === Derived.reader<number>());
//= true
//= true
//= true
//= base number derived number derived string
//= true true

//# level 3 A stored finder in a closure made before it, over rows that a guard selects
type Find = <T extends { id: number; name: string }>(items: T[]) => T | undefined;
interface Row { id: number; name: string }
interface Marked extends Row { mark: string }
const isMarked = (row: Row | Marked): row is Marked => "mark" in row;
const show = (rows: (Row | Marked)[]): string => { const found = find(rows.filter(isMarked)); return found === undefined ? "none" : found.mark; };
function first<T extends { id: number }>(items: T[]): T { return items[0]!; }
const find: Find = first;
console.log(show([{ id: 1, name: "a" }, { id: 2, name: "b", mark: "m" }]));
//= m

//# a generic function is called out of a member that also holds a number
interface I { x: (<T>(x: T) => T) | number } function f(i: I): void { console.log(typeof i.x); if (typeof i.x === "function") console.log(i.x(3), i.x("a")); } f({ x: 1 }); f({ x: y => y });
//= number
//= function
//= 3 a

//# a member that holds a generic function or a number is called where it is a function
interface I { x: (<T>(x: T) => T) | number }
function f(i: I): string { return typeof i.x === "number" ? "n" + i.x : i.x("a") + i.x(1); }
const id = <T>(x: T): T => x;
console.log(f({ x: 3 }), f({ x: id }), f({ x: <T>(y: T): T => y }));
//= n3 a1 a1

//# a stored generic function whose constraint has a length takes a text, an array and an object
function same<T extends { readonly length: number }>(x: T): T { return x; }
function long<T extends { readonly length: number }>(x: T): number { return x.length; }
const f = same, g = long;
console.log(f("ab"), f([1, 2]), f({ length: 3 }).length, g("ab"), g([1, 2, 3]), g({ length: 9 }));
//= ab [1, 2] 3 2 3 9

//# level 3 the present elements of a T[] under another name of the function, and in a function inside another
function present<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); }
const f = present, r = present([1, undefined]); console.log(r.length, r[0] + 1, f(["a"]).length, f([null, 4])[0] + 1);
function outer<U>(us: U[]) { function own<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } const r = own([1, undefined, 5]); return [r[1] + 1, own(us).length]; }
console.log(outer(["x", null]).join(), outer([1]).join());
//= 1 2 1 5
//= 6,1 6,1

//# another name of a function whose T has a bound, called with a text, an array and an instance
function same<T extends { readonly length: number }>(x: T): T { console.log(x.length); return x; }
class L { length = 7; } const f = same; console.log(f("ab"), f([1, 2, 3]).length, f(new L()).length);
//= 2
//= 3
//= 7
//= ab 3 7

//# level 3 an object type whose method has several signatures, some with type parameters
interface Source { get(key: string): string | undefined; get<F>(key: string, fallback: F): string | F; }
class Environment {
  get(key: string): string | undefined; get<F>(key: string, fallback: F): string | F;
  get<F>(key: string, fallback?: F): string | F | undefined { return key === "home" ? "/root" : fallback; }
}
class Deep extends Environment {
  override get(key: string): string | undefined; override get<F>(key: string, fallback: F): string | F;
  override get<F>(key: string, fallback?: F): string | F | undefined { return key === "deep" ? "d" : fallback; }
}
const source: Source = new Environment(), o = { a: 1 }, kept = source.get("q", o), port = source.get("port", 80), f = source.get("q", (x: number) => x + 1);
console.log(source.get("home"), source.get("x"), source.get("home", 80), typeof port === "number" ? port + 1 : port, kept === o, source.get("q", [1, 2]).length, typeof f === "function" ? f(2) : f);
const all: Source[] = [source, new Deep()]; for (const each of all) console.log(each.get("home"), each.get("deep"), each.get("deep", 7));
const some: Source | undefined = [1].length > 0 ? source : undefined, none: Source | undefined = [1].length > 1 ? source : undefined;
console.log(some?.get("home"), some?.get("x", 5), none?.get("home"), none?.get("x", 5));
interface Table<V> { get(k: string): V | undefined; get<D>(k: string, d: D): V | D; }
class Values<V> implements Table<V> {
  readonly held = new Map<string, V>();
  get(k: string): V | undefined; get<D>(k: string, d: D): V | D;
  get<D>(k: string, d?: D): V | D | undefined { const v = this.held.get(k); return v === undefined ? d : v; }
}
const values = new Values<number>(), table: Table<number> = values; values.held.set("a", 1);
function read<V>(t: Table<V>, v: V): V { return t.get("no", v); }
console.log(table.get("a")! + 1, table.get("b"), table.get("b", "d"), read(table, 9) + 1);
//= /root undefined /root 81 true 2 3
//= /root undefined 7
//= undefined d d
//= /root 5 undefined undefined
//= 2 undefined d 10

//# level 3 the signatures with type parameters give what one body of the class gives, in each its own way
interface Conf { a: number; b: string }
interface Settings { get(): Conf; get<K extends keyof Conf>(key: K): Conf[K]; }
class Kept implements Settings {
  readonly c: Conf = { a: 1, b: "z" };
  get(): Conf; get<K extends keyof Conf>(key: K): Conf[K];
  get<K extends keyof Conf>(key?: K): Conf | Conf[K] { return key === undefined ? this.c : this.c[key]; }
}
interface Runner { run<T>(x: T): T; run<T>(x: T, n: number): T[]; }
class Twice implements Runner { run<T>(x: T): T; run<T>(x: T, n: number): T[]; run<T>(x: T, n?: number): T | T[] { return n === undefined ? x : [x, x]; } }
const s: Settings = new Kept(), r: Runner = new Twice();
console.log(s.get().a, s.get("a") + 1, s.get("b").length, r.run(1) + 1, r.run("a", 2).length, r.run(4, 2)[1] + 1, r.run([5], 1)[0][0]);
//= 1 2 1 2 2 5 5

//# compile A method may have overloads with different numbers of type parameters
interface Picker { pick<T>(x: T): T; pick<T, U>(x: T, y: U): T | U; }
function one(p: Picker): number { return p.pick(1); }

//# level 4 A method with a generic fallback may implement an overloaded interface
interface Source { get(key: string): string | undefined; get<F>(key: string, fallback: F): string | F; }
class Loose { get(key: string): string | undefined; get<F>(key: string, fallback: F): string | F; get(key: string, fallback?: unknown): any { return key === "home" ? "/root" : fallback; } }
const source: Source = new Loose();
console.log(source.get("home"), source.get("other", 4));
//= /root 4

//# an arrow returns an A | B that a test narrowed
function f<A, B>(g: () => A | B | null | undefined, d: B): () => A | B | null { return () => { const x = g(); if (x !== undefined) return x; return d; }; }
console.log(f<number, string>(() => null, "d")(), f<number, string>(() => undefined, "d")(), f<number | undefined, string>(() => undefined, "d")(), f<number, string>(() => 3, "d")());
function g<A, B>(g: () => A | B | null | undefined, d: B): () => A | B { return () => { const x = g(); if (x != null) return x; return d; }; }
console.log(g<number, string>(() => null, "d")(), g<number, boolean>(() => undefined, false)(), g<number, string>(() => 3, "d")());
//= null d d 3
//= d false 3

//# level 3 overloads for two and three over one generic implementation, which joins their types
interface Schema<T> { readonly check: (v: unknown) => T | undefined }
const num: Schema<number> = { check: v => typeof v === "number" ? v : undefined }, str: Schema<string> = { check: v => typeof v === "string" ? v : undefined }, bool: Schema<boolean> = { check: v => typeof v === "boolean" ? v : undefined };
function union<A, B>(list: readonly [Schema<A>, Schema<B>]): Schema<A | B>;
function union<A, B, C>(list: readonly [Schema<A>, Schema<B>, Schema<C>]): Schema<A | B | C>;
function union<T>(list: readonly Schema<T>[]): Schema<T> { return { check: v => { for (const s of list) { const r = s.check(v); if (r !== undefined) return r; } return undefined; } }; }
const u = union([num, str, bool]); console.log(u.check(1), u.check("a"), u.check(true), u.check(null));
//= 1 a true undefined

//# a union of two or three schemas with a default type argument
type Result<T> = { readonly success: true; readonly data: T } | { readonly success: false; readonly issues: string[] };
abstract class Schema<T> { abstract check(v: unknown): Result<T>; refine(t: (v: T) => boolean): Schema<T> { return this; } }
class Num extends Schema<number> { check(v: unknown): Result<number> { return typeof v === "number" ? { success: true, data: v } : { success: false, issues: ["n"] }; } }
class Str extends Schema<string> { check(v: unknown): Result<string> { return typeof v === "string" ? { success: true, data: v } : { success: false, issues: ["s"] }; } }
class Bool extends Schema<boolean> { check(v: unknown): Result<boolean> { return typeof v === "boolean" ? { success: true, data: v } : { success: false, issues: ["b"] }; } }
class AnyOf<T> extends Schema<T> { constructor(private readonly tries: readonly ((v: unknown) => Result<T>)[]) { super(); } check(v: unknown): Result<T> { for (const t of this.tries) { const r = t(v); if (r.success) return r; } return { success: false, issues: ["none"] }; } }
function union<A, B, C = never>(m: readonly [Schema<A>, Schema<B>, Schema<C>?]): Schema<A | B | C> { const [a, b, c] = m; const l: ((v: unknown) => Result<A | B | C>)[] = [v => a.check(v), v => b.check(v)]; if (c !== undefined) l.push(v => c.check(v)); return new AnyOf(l); }
const u = union([new Num(), new Str(), new Bool()]); for (const v of [1, "a", true, null]) { const r = u.check(v); console.log(r.success ? r.data : r.issues); } const w = union([new Num(), new Str()]).check("z"); console.log(w.success ? w.data : 0);
//= 1
//= a
//= true
//= ["none"]
//= z

//# A function of an object literal takes its type parameters from the generic method that it is
interface G { n: number; id<T>(x: T): [T, number]; map<T, U>(xs: readonly T[], f: (x: T) => U): U[]; get<T>(o: { v: T; n: number }): T; late<T>(x: T): Promise<T>; size: <T>(xs: readonly T[]) => number }
const g: G = { n: 4, id(x) { return [x, this.n]; }, map(xs, f) { const out = xs.map(x => f(x)); return out; }, get({ v }) { return v; }, async late(x) { return x; }, size(xs) { return xs.length; } };
const h: G = { n: 5, id: x => [x, 0], map: (xs, f) => { const r = []; for (const x of xs) r.push(f(x)); return r; }, get: function ({ v, n }) { return v; }, late: x => Promise.resolve(x), size: xs => -xs.length };
for (const o of [g, h]) console.log(o.id("s")[0], o.id(true)[1], o.map([1, 2], x => x + "a").join(), o.get({ v: "v", n: 1 }), await o.late(2n), o.size(["a"]));
interface Both<R> { with<T>(x: T, r: R): [T, R, R] } const both = <R>(first: R): Both<R> => ({ with(x, r) { return [x, r, first]; } });
const [a, b, c] = both("z").with(1, "y"); console.log(a, b, c); const use = (o: { id<T>(x: T): T }): string => o.id("a") + o.id(1); console.log(use({ id: x => x }), use({ id(x) { return x; } }));
//= s 4 1a,2a v 2n 1
//= s 0 1a,2a v 2n -1
//= 1 y z
//= a1 a1

//# A method with a key of the class's own parameter is that of the interface, and a filter keeps the type of the selected members
interface Kinds { [kind: string]: { readonly a: string; readonly r: unknown } }
interface Guard<R extends Kinds> { knows<K extends keyof R>(kind: K): boolean; can<K extends keyof R>(a: R[K]["a"], kind: K, r: R[K]["r"]): boolean; filter<K extends keyof R>(a: R[K]["a"], kind: K, rs: readonly R[K]["r"][]): R[K]["r"][] }
class Strict<R extends Kinds> implements Guard<R> {
  constructor(private readonly ok: (a: string, r: unknown) => boolean) {}
  knows<K extends keyof R>(kind: K): boolean { return kind !== ""; }
  can<K extends keyof R>(a: R[K]["a"], kind: K, r: R[K]["r"]): boolean { return this.ok(a, r); }
  filter<K extends keyof R>(a: R[K]["a"], kind: K, rs: readonly R[K]["r"][]): R[K]["r"][] { return rs.filter(r => this.can(a, kind, r)); }
}
const lax = <R extends Kinds>(all: Guard<R>): Guard<R> => ({ knows: kind => !all.knows(kind), can: (a, kind, r) => all.can(a, kind, r) || a === "see", filter: (a, kind, rs) => rs.filter(() => a === "see") });
type Shop = { item: { a: "see" | "buy"; r: { price: number } } };
const strict: Guard<Shop> = new Strict<Shop>((a, r) => a === "buy" && typeof r === "object"); const items = [{ price: 1 }, { price: 2 }];
for (const guard of [strict, lax(strict)]) console.log(guard.knows("item"), guard.can("see", "item", items[0]!), guard.can("buy", "item", items[0]!), guard.filter("buy", "item", items).map(i => i.price).join(), guard.filter("see", "item", items).length);
//= true false true 1,2 0
//= false true true  2

//# level 3 a library's callback takes the NonNullable<T> of the caller
import { f } from "Lib/lib.ts"; console.log(f<number | null, number>(3, x => x + 1));
//@ Lib/lib.ts
export function f<T, R>(x: T, g: (x: NonNullable<T>) => R): R { return g(x!); }
//= 4

//# level 3 a library's functions and class that measure a T take a string, an array and an object
import { longest, logged, Sized, isEmpty, total } from "Lib/lib.ts";
console.log(longest("abc", "de"), longest([1, 2], [3]).join(" "), longest({ length: 3, n: 1 }, { length: 2, n: 2 }).n);
console.log(logged("abcd").toUpperCase(), logged([1, 2, 3])[0]);
console.log(new Sized("ab").size(), new Sized([1]).both("xyz"), isEmpty(""), isEmpty([1]), isEmpty(undefined), total(["a", "bc"]), total([[1], [2, 3]]));
//@ Lib/lib.ts
export interface Lengthwise { length: number }
export function longest<T extends Lengthwise>(a: T, b: T): T { return pick(a, b, a.length >= b.length); }
function pick<U extends { length: number }>(a: U, b: U, first: boolean): U { return first ? a : b; }
export function logged<T extends Lengthwise>(x: T): T { console.log(x.length); return x; }
export class Sized<T extends { readonly length: number }> { constructor(readonly v: T) {} size(): number { return this.v.length; } both<U extends { length: number }>(u: U): number { return u.length + this.size(); } }
export function isEmpty<T extends { length: number }>(x: T | undefined): boolean { return x === undefined || x.length === 0; }
export function total<T extends { length: number }>(xs: readonly T[]): number { return xs.reduce((n, x) => n + x.length, 0); }
//= abc 1 2 1
//= 4
//= 3
//= ABCD 1
//= 2 4 true false true 3 3

//# A generic length constraint can be read across a library boundary.
import { via } from "Lib/lib.ts";
console.log(via({ length: 4 })); console.log(via("abc"));
//@ Lib/lib.ts
export function take(x: { length: number }): number { return x.length; }
export function via<T extends { length: number }>(x: T): number { return take(x); }
//= 4
//= 3

//# a method of an interface has a rest parameter of its type parameter, which its body may write
interface Query { select<K extends string[]>(...columns: K): string; }
const query: Query = { select<K extends string[]>(...columns: K): string { columns.push("z"); return `select ${columns.length === 0 ? "*" : columns.join(", ")} from users`; } };
console.log(query.select("name", "age"), "|", query.select()); const xs = ["a"]; console.log(query.select(...xs), xs.length, query.select("b", ...xs));
//! Using '["name", "age"]' under the writable array constraint 'string[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.
//! Using '[]' under the writable array constraint 'string[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.
//! Using '["b", ...string[]]' under the writable array constraint 'string[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.

//# such a method takes any arguments, and none
interface Emitter { emit<A extends readonly unknown[]>(name: string, ...args: A): number; }
const e: Emitter = { emit<A extends readonly unknown[]>(name: string, ...args: A): number { return name.length + args.length; } };
console.log(e.emit("x", 1, "y", true), e.emit("zz"));
class C implements Emitter { emit<A extends readonly unknown[]>(name: string, ...args: A): number { return args.length; } }
const c: Emitter = new C(); console.log(c.emit("a", 1));
//= 4 2
//= 1

//# level 4 A method that mutates its generic rest tuple requires a writable array type
// spec: CMP-HIL-004(5), CMP-HIL-009(1)
import { Q } from "Lib/lib.ts";
console.log(new Q().select("a", "b"), new Q().select());
//@ Lib/lib.ts
export class Q { select<K extends string[]>(...columns: K): string { columns.push("!"); return columns.join(); } }
//! Using '["a", "b"]' under the writable array constraint 'string[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.
//! Using '[]' under the writable array constraint 'string[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.

//# a library's method, function and constant with a rest parameter of its type parameter
import { Q, select, log, join } from "Lib/lib.ts";
const xs = ["x"]; console.log(new Q().select("a", "b"), new Q().select(), new Q().select(...xs), xs.length);
console.log(log(1, "a", 2, true), log(2), log(3, 4, 5), log(4, null, undefined), join("-", 1, "b"), join("-", 1, 2), join("+"));
//@ Lib/lib.ts
export class Q { select<K extends readonly string[]>(...columns: K): string { const result = [...columns]; result.push("!"); return result.join(); } }
export function select<K extends string[]>(...columns: K): K { return columns; }
export function count<A extends any[]>(...a: A): number { return a.length; }
export function log<A extends unknown[]>(level: number, ...a: A): string { return level + a.map(x => String(x)).join(); }
export const join = <A extends readonly (string | number)[]>(sep: string, ...a: A): string => a.join(sep);
//= a,b,! ! x,! 1
//= 1a,2,true 2 34,5 4null,undefined 1-b 1-2 

//# a library's function that gives such an array back
import { Q, select, pick } from "Lib/lib.ts";
console.log(new Q().select("a", "b"), select("a", "b").join(), pick({ a: 1, b: 2 }, "a", "b"));
//@ Lib/lib.ts
export class Q { select<K extends readonly string[]>(...columns: K): string { return columns.join(); } }
export function select<K extends readonly string[]>(...columns: K): K { return columns; }
export function pick<T, K extends readonly (keyof T)[]>(x: T, ...keys: K): number { return keys.length; }
//= a,b a,b 2

//# a class and a literal implement such a method, and only read the array
interface Query { select<K extends string[]>(...columns: K): string; }
const query: Query = { select<K extends string[]>(...columns: K): string { return `select ${columns.length === 0 ? "*" : columns.join(", ")} from users`; } };
console.log(query.select("name", "age"), "|", query.select());
class Q implements Query { select<K extends string[]>(...columns: K): string { return columns.map(c => c + "!").join(); } all<K extends string[]>(xs: K): number { return xs.length; } }
const q: Query = new Q(); console.log(q.select("a", "b"), new Q().select("c"), new Q().all(["x"]));
//= select name, age from users | select * from users
//= a!,b! c! 1

//# a function type with a rest parameter of its type parameter
function f(g: <A extends unknown[]>(...a: A) => number): number { return g(1, "a") + g(); }
console.log(f(<A extends unknown[]>(...a: A): number => a.length), f((...a) => a.length + 1));
type Log = <A extends unknown[]>(m: string, ...a: A) => string;
const log: Log = (m, ...a) => m + a.length; console.log(log("x", 1, 2), log("y"));
//= 2 4
//= x2 y0

//# alone Generic code passes on the arguments of a function of any parameters
function memoize<A extends unknown[], R>(f: (...args: A) => R, key: (...args: A) => string): (...args: A) => R {
  const kept = new Map<string, R>();
  return (...args: A): R => { const k = key(...args); const known = kept.get(k); if (known !== undefined) return known; const made = f(...args); kept.set(k, made); return made; };
}
let calls = 0; const add = memoize((a: number, b: number): number => { calls++; return a + b; }, (a, b) => `${a}|${b}`); console.log(add(1, 2), add(1, 2), add(2, 1), calls);
const loud = memoize((s: string, n?: number): string => s.repeat(n ?? 2), (s: string, n?: number) => s + n); console.log(loud("a"), loud("a", 3), loud("b"));
const total = memoize((...n: number[]): number => n.reduce((a, b) => a + b, 0), (...n) => n.join()); console.log(total(1, 2, 3), total());
class Hook<A extends unknown[]> { private readonly fs: ((...args: A) => void)[] = [];
  on(f: (...args: A) => void): () => void { this.fs.push(f); return () => { const i = this.fs.indexOf(f); if (i >= 0) this.fs.splice(i, 1); }; }
  emit(...args: A): number { for (const f of [...this.fs]) f(...args); return this.fs.length; } }
const h = new Hook<[string, number]>(); const off = h.on((s, n) => console.log(s, n)); h.on((s) => console.log("one", s)); h.on(() => console.log("none"));
console.log(h.emit("a", 1)); off(); console.log(h.emit("b", 2)); const e = new Hook<[]>(); e.on(() => console.log("e")); console.log(e.emit());
function twice<A extends unknown[]>(f: (...args: A) => void, ...args: A): void { f(...args); f(...args); }
twice((...xs: number[]) => { xs.sort((a, b) => a - b); console.log(xs.join(), xs.push(0)); }, 3, 1, 2);
const bind = <A, B extends unknown[], R>(f: (a: A, ...rest: B) => R, a: A): ((...rest: B) => R) => (...rest) => f(a, ...rest); console.log(bind((a: number, b: number, c: string) => a + b + c, 1)(2, "!"));
const compose = <A extends unknown[], B, C>(f: (...args: A) => B, g: (b: B) => C) => (...args: A): C => g(f(...args)); console.log(compose((a: number, b: number) => a * b, (n) => `=${n}`)(6, 7));
//= 3 3 3 2
//= aa aaa bb
//= 6 0
//= a 1
//= one a
//= none
//= 3
//= one b
//= none
//= 2
//= e
//= 1
//= 1,2,3 4
//= 1,2,3 4
//= 3!
//= =42

//# alone Generic code keeps, reads and passes on such arguments in closures and async functions
function traced<A extends unknown[], R>(f: (...args: A) => R, log: string[]): (...args: A) => R { return (...args) => { log.push(`${args.length}:${args.join("/")}`); return f(...args); }; }
const log: string[] = []; const t = traced((a: number, b: string) => a + b.length, log); console.log(t(1, "abc"), log.join());
async function retry<A extends unknown[], R>(times: number, f: (...args: A) => Promise<R>, ...args: A): Promise<R> { for (let i = 1; ; i++) { try { return await f(...args); } catch (e) { if (i === times) throw e; } } }
let n = 0; console.log(await retry(3, async (s: string, k: number) => { if (++n < 3) throw new Error("no"); return s + k + n; }, "v", 1));
const once = <A extends unknown[], R>(f: (...args: A) => R): ((...args: A) => R) => { let held: { value: R } | undefined; return (...args) => (held ??= { value: f(...args) }).value; };
const o = once((x: number) => x * 2); console.log(o(2), o(50));
//= 4 2:1/abc
//= v13
//= 4 4

//# Generic code that writes the arguments through their bound does not take a tuple
function longer<A extends unknown[]>(...args: A): A { args.push(1); return args; }
console.log(longer(1, "a").length);
//! Using '[number, string]' under the writable array constraint 'unknown[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.

//# A definition that hands its arguments to one that writes them through the bound does not take a tuple either
function shorter<B extends unknown[]>(b: B): void { b.pop(); }
function keep<A extends unknown[]>(...args: A): A { shorter(args); return args; }
console.log(keep(1, "a").length);
//! Using '[number, string]' under the writable array constraint 'unknown[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.

//# Methods take the arguments of a function of any parameters
class Runner { private n = 0; run<A extends unknown[], R>(f: (...a: A) => R, ...a: A): R { this.n++; return f(...a); } static of<A extends unknown[]>(...a: A): A { return a; } }
console.log(new Runner().run((a: number, b: string) => a + b, 1, "x"), Runner.of(1, "a")[1].length);
//= 1x 1

//# A method that a subclass overrides with one that writes them does not
class Base { run<A extends unknown[]>(...a: A): A { return a; } }
class Odd extends Base { override run<A extends unknown[]>(...a: A): A { a.push(1); return a; } }
const b: Base = new Odd(); console.log(b.run(1, "a").length);
//! Using '[number, string]' under the writable array constraint 'unknown[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.

//# alone An event emitter whose events are tuples: `Events[K]` is stored, passed on and kept for later
type L<A extends unknown[]> = (...args: A) => void;
class Em<Ev extends Record<string, unknown[]>> { private readonly m: { [K in keyof Ev]?: L<Ev[K]>[] } = {}; on<K extends keyof Ev>(e: K, f: L<Ev[K]>): void { const l = this.m[e] ?? []; l.push(f); this.m[e] = l; } emit<K extends keyof Ev>(e: K, ...args: Ev[K]): number { const l = this.m[e] ?? []; for (const f of l) f(...args); return l.length; } }
const e = new Em<{ add: [number, string]; end: [] }>(); e.on("add", (n, s) => console.log(n, s)); e.on("end", () => console.log("end")); console.log(e.emit("add", 1, "x"), e.emit("end"));
//= 1 x
//= end
//= 1 1

//# alone The arguments of an event wait in a closure
class Em<Ev extends Record<string, unknown[]>> { private readonly m: { [K in keyof Ev]?: ((...a: Ev[K]) => void)[] } = {}; private q: (() => void)[] = []; on<K extends keyof Ev>(e: K, f: (...a: Ev[K]) => void): void { (this.m[e] ??= []).push(f); } emit<K extends keyof Ev>(e: K, ...args: Ev[K]): boolean { this.q.push(() => { for (const f of this.m[e] ?? []) f(...args); }); return true; } flush(): void { this.q.forEach((f) => f()); } }
const e = new Em<{ add: [number, string]; no: [] }>(); e.on("add", (n, s) => console.log(n, s)); e.on("add", () => console.log("any")); e.emit("add", 1, "x"); e.flush();
//= 1 x
//= any

//# alone A type argument that is written out, in an annotation and in `extends`
class Hook<A extends unknown[]> { emit(f: (...a: A) => string, ...a: A): string { return f(...a); } } interface Box<A extends unknown[]> { readonly run: (...a: A) => string } type L<A extends unknown[]> = (...a: A) => void; class Sub extends Hook<[string, number]> {} const use = (h: Hook<[string, number]>, b: Box<[number]>, l: L<[]>): string => { l(); return h.emit((s, n) => s.repeat(n), "x", 3) + b.run(1); }; console.log(use(new Sub(), { run: (n) => `${n}` }, () => console.log("l")));
//= l
//= xxx1

//# The text of a key of any object
function f<T extends Record<string, unknown>, K extends keyof T>(o: T, k: K): string { return String(k); } console.log(f({ a: 1 }, "a"));
//= a

//# A class that writes its array does not take a tuple by an annotation either
class Hook<A extends unknown[]> { constructor(readonly a: A) {} grow(): void { this.a.push(1); } } const use = (h: Hook<[string]>): void => h.grow(); use(new Hook(["a"]));
//! Using '[string]' under the writable array constraint 'unknown[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.

//# A class that reads the elements of its `Events[K]` takes arrays that hold them otherwise
class Em<Ev extends Record<string, unknown[]>> { text<K extends keyof Ev>(k: K, ...n: Ev[K]): string { return n.map((x) => typeof x).join(); } }
console.log(new Em<{ a: [number]; b: [string, number] }>().text("a", 2));
//= number

//# level 3 A key of any object asserted to a string or a number, which is tested
function upper<T, K extends keyof T>(o: T, k: K): string { const s = k as string; return s.toUpperCase(); }
function next<T, K extends keyof T>(o: T, k: K): number { return (k as number) + 1; }
console.log(upper({ ab: 1 }, "ab"), next(["x"], 0));
//= AB 1

//# level 3 A key that is a number asserted to a string
function text<T, K extends keyof T>(o: T, k: K): string { return k as string; }
console.log(text(["x"], 0));
//^ trap TypeMismatch

//# a class whose type parameter only a private field names, which nothing uses: its instances are of one type
class Key<T> { private readonly _type?: T; constructor(readonly name: string) {} toString(): string { return `Key(${this.name})`; } }
function key<T>(name: string): Key<T> { return new Key<T>(name); }
const m = new Map<Key<unknown>, unknown>();
function put<T>(k: Key<T>, v: T): void { m.set(k, v); }
const a = key<number>("a"), b = new Key<string>("b");
put(a, 1); put(b, "x");
console.log(m.get(a), m.get(b), m.has(key("a")), m.size, `${[...m.keys()].join()}`);
const u: Key<unknown> = a; console.log(u === a, u instanceof Key);
const list: readonly Key<unknown>[] = [a, b]; console.log(list.map(k => k.name).join());
interface R<T> { readonly key: Key<T>; readonly n: number }
const r: R<number> = { key: a, n: 1 }; const s: R<unknown> = r; console.log(s.key === a);
//= 1 x false 2 Key(a),Key(b)
//= true true
//= a,b
//= true

//# such a class of a library
import { Key, key, Table } from "Lib/keys.ts";
const a = key<number>("a"), b = new Key<string>("b");
const t = new Table().set(a, 1);
console.log(t.has(a), t.has(b));
const m = new Map<Key<unknown>, number>([[a, 1]]); console.log(m.get(a), m.get(b));
//@ Lib/keys.ts
export class Key<T> { private readonly _type?: T; constructor(readonly name: string) {} }
export function key<T>(name: string): Key<T> { return new Key<T>(name); }
export class Table { readonly #m = new Map<Key<unknown>, unknown>(); set<T>(k: Key<T>, v: T): this { this.#m.set(k, v); return this; } has(k: Key<unknown>): boolean { return this.#m.has(k); } }
//= true false
//= 1 undefined
