//# alone A fixed spread supplies one JSON argument
console.log(JSON.stringify(...[1]));
//= 1

//# json, a local json name resolves normally
function f(): number {
    const JSON = { parse(text: string) { return text.length + 1; } };
    return JSON.parse("abc");
}
console.log(f());
//= 4

//# json, dictionary keys do not use array methods as context
const keys: JsonValue = { keys: ["a"] };
const values: JsonValue = { values: ["b"] };
const entries: JsonValue = { entries: ["c"] };
const nested: JsonValue = { inner: [{ keys: ["d"] }] };
const quoted: JsonValue = { "keys": ["e"] };
const empty: JsonValue = { keys: [], other: [] };
function print(value: JsonValue): void { console.log(JSON.stringify(value)); }
print(keys);
print(values);
print(entries);
print(nested);
print(quoted);
print({ values: ["f"] });
print(empty);
//= {"keys":["a"]}
//= {"values":["b"]}
//= {"entries":["c"]}
//= {"inner":[{"keys":["d"]}]}
//= {"keys":["e"]}
//= {"values":["f"]}
//= {"keys":[],"other":[]}

//# json, json values cross separately compiled declarations
export class Result { emit(value: JsonValue): void { console.log(JSON.stringify(value)); } }
new Result().emit({ n: 1 });
//= {"n":1}

//# json, json values cross separately compiled declarations
import { echo } from "Lib/lib.ts";
console.log(JSON.stringify(echo({ b: 2, a: [true] })));
//@ Lib/lib.ts
export function echo(value: Record<string, JsonValue>): Record<string, JsonValue> { return value; }
//= {"b":2,"a":[true]}

//# level 2 Refused for accessing an object through `any` or `unknown` — json, parse returns a narrowable json value
function show(value: JsonValue): string {
    if (value === null) return "null";
    if (typeof value === "boolean") return value ? "true" : "false";
    if (typeof value === "string") return value;
    if (typeof value === "number") return 1 / value === -Infinity ? "negative zero" : String(value);
    if (Array.isArray(value)) return "array " + value.length;
    const object: JsonObject = value;
    return show(object["__proto__"] ?? null) + " " + show(object["b"] ?? null);
}
for (const text of ["null", "false", "-0", '"text"', "[]", '{"__proto__":[true],"b":1,"b":2}'])
    console.log(show(JSON.parse(text)));
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 3 json, replaced members leave no trace
const text = '{"b":{"x":[1,2],"9":0,"x":{"k":1,"k":2},"1":3},"a":"\\ud800","a":[{}],"b2":[],"a":"end"}';
console.log(JSON.stringify(JSON.parse(text)));
//= {"b":{"1":3,"9":0,"x":{"k":2}},"a":"end","b2":[]}

//# level 3 JSON omits methods inside an array.
const u: unknown = [1, { a: 1, m(): void {} }]; console.log(JSON.stringify(u));
//= [1,{"a":1}]

//# level 3 A Set with no enumerable own properties serializes as an empty object.
const u: unknown = [new Set<number>([1])]; console.log(JSON.stringify(u));
//= [{}]

//# level 3 json, stringify writes the json data an unknown holds
const r: Record<string, unknown[] | number> = { a: [1], b: 2 }; const t: [number, unknown] = [1, 'a']; const o: object = [1]; console.log(JSON.stringify(r), JSON.stringify(t), JSON.stringify(o));
//= {"a":[1],"b":2} [1,"a"] [1]

//# level 3 json, stringify writes the json data an unknown holds
const a: unknown[] = []; a.push(a); try { JSON.stringify(a); } catch (e) { console.log(e); } let d: unknown = 0; for (let i = 0; i < 129; ++i) d = [d]; try { JSON.stringify(d); } catch (e) { console.log(e); }
//= TypeError: JSON.stringify cannot serialize a cycle
//= RangeError: JSON.stringify limit exceeded

//# level 3 json, the limit applies to each token
const row = '"' + "x".repeat(16 * 1024 * 1024 + 1) + '"';
try { JSON.parse(row); } catch (error) { console.log(error instanceof RangeError); }
console.log(JSON.stringify(JSON.parse('{"a":' + "[" + "0,".repeat(1000) + "0]" + ',"a":1}')));
//= true
//= {"a":1}

//# level 3 json, the text of a value that is undefined traps
function f(x: number | null | undefined): string { return JSON.stringify(x); }
function g(x?: { [k: string]: number[] | undefined }): string { return JSON.stringify(x); }
console.log(f(1), f(null), g({ a: [1], b: undefined }));
try { g(); } catch { console.log('caught'); }
//^ trap TypeMismatch: main.ts:2:72: LibraryHolds for string

//# A checked assertion is outside the profile when no value of the source type can have the run-time representation the target needs
const result = JSON.parse('{"n":1}') as Record<string, number>;
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# A checked assertion is outside the profile when no value of the source type can have the run-time representation the target needs
const result = JSON.parse('{"n":1}') as { n: number };
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# A checked assertion is outside the profile when no value of the source type can have the run-time representation the target needs
function check(value: JsonObject): void { const result = value as Record<string, number>; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# A checked assertion is outside the profile when no value of the source type can have the run-time representation the target needs
function check(value: JsonValue | bigint): void { const result = value as number[]; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 3 A recursive JSON alias can be passed to a JSON reader.
type J = boolean | number | string | J[] | { [key: string]: J };
function emit(value: JsonValue): void { console.log(JSON.stringify(value)); }
const j: J = { keys: ["a"] };
emit(j);
//= {"keys":["a"]}

//# alone A nested Map serializes its enumerable properties
function f(x: { a: Map<string, number> }) { console.log(JSON.stringify(x)); }
f({ a: new Map<string, number>([["a", 2]]) });
//= {"a":{}}

//# alone Stringification calls a supplied toJSON method
console.log(JSON.stringify({ toJSON: () => 1 }));
//= 1

//# type alias 'J' circularly references itself
type J = null | boolean | number | string | J[] | Record<string, J>; const value: J = null;
//! TS2456

//# type alias 'J' circularly references itself
type J = null | boolean | number | string | J[] | D; type D = Record<string, J>; const value: J = null;
//! TS2456
//! TS2456

//# dictionary read, a literals entries take their storage from the dictionary arm
const some = (): boolean => true;
const v: JsonValue = {
    keys: some() ? ["a"] : [],
    values: (["b"]),
    map: { entries: ["c"], name: [1], filter: { keys: [] } },
    at: ["d"].map(x => x + "!"),
    "0": [2],
};
console.log(JSON.stringify(v));
const wide: Record<string, JsonValue> | string[] = { keys: some() ? ["a"] : [], values: [1] };
if (!Array.isArray(wide)) console.log(JSON.stringify(wide));
//= {"0":[2],"keys":["a"],"values":["b"],"map":{"entries":["c"],"name":[1],"filter":{"keys":[]}},"at":["d!"]}
//= {"keys":["a"],"values":[1]}

//# level 2 Refused for asserting an object type without a distinguishing tag — json, a union can supply an array with different storage from json arrays
function first(value: JsonValue | number[]): number {
    return (value as number[])[0];
}
const numbers: number[] = [1];
console.log(first(numbers));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for accessing an object through `any` or `unknown` — json, compatible json assertions run
const value = JSON.parse('{"n":1}') as Record<string, JsonValue>;
console.log(JSON.stringify(value));
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 3 json, compatible json assertions run
const value = JSON.parse('null') as null;
console.log(value === null);
//= true

//# level 3 json, json alias and profile values share containers
type J = null | boolean | number | string | J[] | D;
interface D { [k: string]: J | undefined }
function fromProfile(x: JsonValue): J { return x; }
function toProfile(x: J): JsonValue { return x; }
class Box { value: J = [{n: 1}]; }
const j: J = new Box().value;
if (Array.isArray(j)) {
    const items = fromProfile(toProfile(j)) as J[];
    const obj = items[0] as D;
    const n = obj["n"];
    if (typeof n === "number") obj["n"] = n + 1;
    console.log(j.length, JSON.stringify(j));
}
//= 1 [{"n":2}]

//# json, recursive json aliases use json storage
type J = null | boolean | number | string | J[] | D; interface D extends Record<string, J> {}
const j: J = { keys: ["a"] };
console.log(JSON.stringify(j));
//= {"keys":["a"]}

//# json, recursive json aliases use json storage
type J = null | boolean | number | string | J[] | { [key: string]: J };
const j: J = { keys: ["a"] };
console.log(JSON.stringify(j));
//= {"keys":["a"]}

//# level 3 json, the text of a value that is undefined traps
function f(x: number | null | undefined): string { return JSON.stringify(x); }
function g(x?: { [k: string]: number[] | undefined }): string { return JSON.stringify(x); }
console.log(f(1), f(null), g({ a: [1], b: undefined }));
//= 1 null {"a":[1]}

//# `JSON.parse(text: string): JsonValue` parses one complete JSON text.
const value: unknown = JSON.parse("{\"a\": [1, true, null]}");
console.log(typeof value);
//= object

//# `JsonValue` is the closed union `null | boolean | number | string | JsonValue[] | JsonObject`
const list: JsonValue[] = [];
const object: JsonObject = {};
const values: JsonValue[] = [null, true, 1, "a", list, object];
console.log(values.length);
//= 6

//# level 2 Refused for accessing an object through `any` or `unknown` — A checked assertion
const list = JSON.parse("{}") as JsonValue[];
console.log(list.length);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# an assertion to another array … (`JSON.parse(s) as number[][]`) is outside the profile
const s = "[[1]]";
const rows = JSON.parse(s) as number[][];
console.log(rows.length);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# level 3 `JSON` in a variable, and its functions as values
const j = JSON;
console.log(j.stringify(j.parse("{\"a\":[1,2]}")), j.stringify({ b: 1 }));
const read = JSON["parse"];
const write: (x: number[]) => string = JSON["stringify"];
console.log(JSON.stringify(read("[true]")), write([1]), JSON.stringify(j["parse"]("3")));
const { parse } = JSON;
console.log(JSON.stringify(parse("[1]")));
//= {"a":[1,2]} {"b":1}
//= [true] [1] 3
//= [1]

//# alone JSON can be observed as an object
const j = JSON;
console.log(typeof j);
//= object

//# stringify, literals and constants keep their written order at any depth
const o = { b: 1, a: [1, 2] };
o.b = 5;
console.log(JSON.stringify(o), JSON.stringify([{ z: { y: [{ x: 1 }] } }, undefined]));
//= {"b":5,"a":[1,2]} [{"z":{"y":[{"x":1}]}},null]

//# level 3 stringify, toJSON of an object in an unknown receives its key
class P { toJSON(key: string): unknown { return "<" + key + ">"; } }
const whole: unknown = new P(), list: unknown = [new P()], entry: Record<string, unknown> = { a: new P() };
console.log(JSON.stringify(whole), JSON.stringify(list), JSON.stringify(entry));
//= "<>" ["<0>"] {"a":"<a>"}

//# alone A type alias of the program may hold itself in an array, a tuple, a dictionary, a Map or a Set
type R = string | number | R[];
const r: R = [1, ["a", 2]];
function depth(x: R): number { return Array.isArray(x) ? 1 + Math.max(0, ...x.map(depth)) : 0; }
type Tree = { [k: string]: string | Tree };
const t: Tree = { a: "x", b: { c: "y" } };
function leaves(x: Tree): number { let n = 0; for (const k of Object.keys(x)) { const v = x[k]; n += typeof v === "string" ? 1 : leaves(v); } return n; }
type E = number | [string, E, E];
const e: E = ["+", 1, ["*", 2, 3]];
function ev(x: E): number { if (typeof x === "number") return x; const [op, a, b] = x; return op === "+" ? ev(a) + ev(b) : ev(a) * ev(b); }
type M = number | Map<string, M>;
const m: M = new Map<string, M>([["a", 1], ["b", new Map<string, M>([["c", 2]])]]);
function total(x: M): number { if (typeof x === "number") return x; let s = 0; for (const v of x.values()) s += total(v); return s; }
type A = string | B[]; type B = number | A[];
const ab: A = [1, ["x", [2]]];
console.log(depth(r), leaves(t), ev(e), total(m), JSON.stringify(ab), JSON.stringify(t));
console.log(r, t);
//= 2 2 7 3 [1,["x",[2]]] {"a":"x","b":{"c":"y"}}
//= [1, ["a", 2]] { a: "x", b: { c: "y" } }

//# A recursive union can hold a set of its own values
type Branch = string | Set<Branch>;
function count(x: Branch): number { if (typeof x === "string") return 1; let n = 0; for (const item of x) n += count(item); return n; }
const b = new Set<Branch>(["a", new Set<Branch>(["b", "c"])]);
console.log(count(b));
//= 3

//# alone A type alias that holds itself may take a type parameter, and hold itself in a function or a class instance
type Nested<X> = X | Nested<X>[];
function flatten<X>(xs: Nested<X>[]): X[] {
  const out: X[] = [];
  const go = (x: Nested<X>): void => { if (Array.isArray(x)) x.forEach(go); else out.push(x as X); };
  xs.forEach(go);
  return out;
}
type F = number | ((x: F) => F);
const add: F = x => y => typeof x === "number" && typeof y === "number" ? x + y : 0;
function ap(f: F, x: F): F { return typeof f === "function" ? f(x) : f; }
class Box<T> { constructor(readonly v: T) {} }
type N = number | Box<N>;
function depth(x: N): number { return x instanceof Box ? 1 + depth(x.v) : 0; }
type S1 = string | S1[]; type S2 = string | S2[];
const a: S1[] = ["p"]; const same: S2[] = a; same.push(["q"]);
console.log(flatten<number>([1, [2, [3]]]).join(), flatten(["a", ["b"]]).length, ap(ap(add, 3), 4) === 7, depth(new Box<N>(new Box<N>(2))), a.length);
//= 1,2,3 2 true 2 2

//# alone A cycle among the values of such an alias is found when it is written as JSON
type S = number | S[];
const s: S[] = [1]; s.push(s);
try { console.log(JSON.stringify(s)); } catch (e) { console.log(e instanceof TypeError); }
//= true

//# alone A self-referential array without a type guard has no storage
type N = N[] | null;
const n: N = [null];
//! = Caldril cannot yet compile an unguarded recursive type. Use one concrete type at the declaration and at this use, or convert the value explicitly.

//# alone What JSON.parse gives is not asserted to be a union whose array could hide another item
type R = string | R[];
const r = JSON.parse('[1]') as R;
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# alone A dictionary may be in a union beside primitives and arrays
type D = string | string[] | { [k: string]: string };
function f(d: D): string { return typeof d === "string" ? "s" : Array.isArray(d) ? "a" + d.length : "d" + (Object.hasOwn(d, "k") ? d["k"] : "?"); }
console.log(f("x"), f(["q"]), f({ k: "v" }), f({}));
//= s a1 dv d?

//# alone A union of dictionaries cannot select a writable field type
type D = { [k: string]: string } | { [k: string]: number };
const d: D = { a: 1 };
//! = Caldril cannot yet compile an object literal with unknown keys. Declare the required fields explicitly and check a discriminating property before using a narrower type.

//# what flatMap gives is stored as JSON, whether the function gives an element or an array of them
type Json = string | number | boolean | null | Json[] | { [k: string]: Json };
const ks = ["b", "a"];
const pairs: Json = ks.flatMap(k => [k, k]);
const some: Json = ks.flatMap(k => k === "a" ? k : [k, 1]);
const same: Json = ks.flatMap(k => k);
console.log(JSON.stringify([pairs, some, same]));
//= [["b","b","a","a"],["b",1,"a"],["b","a"]]

//# JSON serializes a dictionary and an empty object for a Map.
const d: Record<string, number> = { a: 1 }; const m: unknown = new Map([["a", 1]]);
console.log(JSON.stringify([d as unknown, m]));
//= [{"a":1},{}]

//# level 3 a dictionary that generic code made is JSON data as unknown
function mk<V>(v: V): unknown { const r: Record<string, V> = { a: v }; return r; }
console.log(JSON.stringify(mk(1)), JSON.stringify([mk("x"), mk(mk(true))]));
const w: Record<string, number | undefined> = { a: undefined, b: 2 }; console.log(JSON.stringify(w as unknown));
//= {"a":1} [{"a":"x"},{"a":{"a":true}}]
//= {"b":2}

//# alone an error lacks a member that only an unrelated class declares as a method
class Sender { code(): number { return 1; } } const o: object = new Error("e"); console.log("code" in o, new Sender().code());
//= false 1

//# JSON.stringify takes the value that no case is left for.
type Shape = { kind: "a"; n: number } | { kind: "b" };
function size(shape: Shape): number {
  switch (shape.kind) {
    case "a": return shape.n;
    case "b": return 0;
    default: { const rest: never = shape; throw new Error(`no case for ${JSON.stringify(rest)}`); }
  }
}
console.log(size({ kind: "a", n: 2 }) + size({ kind: "b" }));
//= 2

//# stringify, a constant whose field holds another object
const o = { b: 1, a: { c: 1 } };
console.log(JSON.stringify(o));
//= {"b":1,"a":{"c":1}}

//# level 3 stringify asks an object for its members: optional ones, those of a class, and those that its type here does not name
interface User { id: number; tags?: string[]; at: { x: number; y: number | null } }
const show = (u: User): string => JSON.stringify(u);
const u: User = { id: 2, at: { x: 1, y: 2 } }; console.log(show(u)); u.tags = ["q"]; console.log(show(u));
class P { constructor(public x: number, public y = 2) {} len(): number { return this.x; } get d(): number { return 1; } }
class Q extends P { z = "z"; list = [new P(1)]; }
const p: { x: number } = new Q(3); console.log(JSON.stringify(p), JSON.stringify({ p: new P(5) }));
type Sh = { kind: "c"; r: number } | { kind: "s"; w: number }; const xs: Sh[] = [{ kind: "c", r: 1 }, { kind: "s", w: 1 }];
console.log(JSON.stringify(xs), JSON.stringify({ a: xs[1] } as Record<string, Sh | undefined>));
const save = <T,>(v: T): string => JSON.stringify(v); console.log(save({ a: 1, b: [true] }), save(new P(1)), save("x"));
//= {"id":2,"at":{"x":1,"y":2}}
//= {"id":2,"at":{"x":1,"y":2},"tags":["q"]}
//= {"x":3,"y":2,"z":"z","list":[{"x":1,"y":2}]} {"p":{"x":5,"y":2}}
//= [{"kind":"c","r":1},{"kind":"s","w":1}] {"a":{"kind":"s","w":1}}
//= {"a":1,"b":[true]} {"x":1,"y":2} "x"

//# stringify of what a map callback returns, of a literal with a spread or a computed key, and of an object that holds itself
const rows = [{ id: 1, n: "a" }, { id: 2, n: "b" }], base = { a: 1, b: { c: 2 } }, k = "z";
console.log(JSON.stringify(rows.map(r => ({ id: r.id }))), JSON.stringify({ ...base, d: 3 }), JSON.stringify({ [k]: 1 }));
type Tree = { v: number; kids: Tree[]; up?: Tree }; const t: Tree = { v: 1, kids: [{ v: 2, kids: [] }] }; console.log(JSON.stringify(t));
t.up = t; try { JSON.stringify(t); } catch (e) { console.log(e instanceof TypeError); }
//= [{"id":1},{"id":2}] {"a":1,"b":{"c":2},"d":3} {"z":1}
//= {"v":1,"kids":[{"v":2,"kids":[]}]}
//= true

//# stringify calls the toJSON that a type declares
class M { constructor(readonly v: number) {} toJSON(): { value: number } { return { value: this.v }; } }
class D { private at = 1; toJSON(): string { return "d" + String(this.at); } }
console.log(JSON.stringify(new M(3)), JSON.stringify({ m: new M(1), l: [new D()] }));
//= {"value":3} {"m":{"value":1},"l":["d1"]}

//# stringify with an indent, and with the names to write
const o = { a: [], b: {}, c: [1, "x\"{,:"], d: { a: null } };
console.log(JSON.stringify(o, null, 2)); console.log(JSON.stringify(o, ["d", "a"]), JSON.stringify([o], ["b"], "--"));
console.log(JSON.stringify(o, undefined, 0) === JSON.stringify(o), JSON.stringify([1], null, 12).length, ["a"].map(JSON.stringify));
//= {
//=   "a": [],
//=   "b": {},
//=   "c": [
//=     1,
//=     "x\"{,:"
//=   ],
//=   "d": {
//=     "a": null
//=   }
//= }
//= {"d":{"a":null},"a":[]} [
//= --{
//= ----"b": {}
//= --}
//= ]
//= true 15 ["\"a\""]

//# level 3 stringify lists public fields only, omitting private, protected and # fields
class A { #own = 1; private pw = 2; protected at = 3; name = "a"; sum(): number { return this.#own + this.pw; } }
const f = (n: { name: string }): string => JSON.stringify(n); const u: unknown = new A();
console.log(JSON.stringify(new A()), f(new A()), JSON.stringify(u));
//= {"name":"a"} {"name":"a"} {"name":"a"}

//# alone JSON.stringify omits function fields
interface F { n: number; f: () => void }
const g = (f: F): string => JSON.stringify(f);
console.log(g({ n: 3, f() {} }));
//= {"n":3}

//# JSON includes the Date on the original object.
class A { name = "t"; at = new Date(0); } const f = (n: { name: string }): string => JSON.stringify(n); console.log(f(new A()));
//= {"name":"t","at":"1970-01-01T00:00:00.000Z"}

//# level 3 a parsed object says whether it has a member, and the member is read after the test
interface User { id: number; name: string; tags: string[] }
function toUser(v: unknown): User | null {
  if (typeof v !== "object" || v === null || !("id" in v) || typeof v.id !== "number" || !("name" in v) || typeof v.name !== "string" || !("tags" in v) || !Array.isArray(v.tags)) return null;
  const tags: string[] = []; for (const t of v.tags) { if (typeof t !== "string") return null; tags.push(t); }
  return { id: v.id, name: v.name, tags };
}
console.log(toUser(JSON.parse('{"id":1,"name":"a","tags":["x"]}')), toUser(JSON.parse('{"id":"1"}')), toUser([1]), toUser({ id: 2, name: "n", tags: [] }));
const v: unknown = JSON.parse('{"a":{"b":3,"n":null},"z":1}');
if (typeof v === "object" && v !== null && "a" in v && !("c" in v)) {
  const { a } = v; console.log(a, v["a"], v?.a, [v], JSON.stringify(v));
  if (typeof v.a === "object" && v.a !== null && "n" in v.a) console.log(v.a.n);
}
const said = (e: unknown): string => typeof e === "object" && e !== null && "message" in e ? String(e.message) : "none";
console.log(said(new Error("e")), said(JSON.parse('{"message":"m"}')), said({ message: 2 }), said({}), said(null));
//= { id: 1, name: "a", tags: ["x"] } null null { id: 2, name: "n", tags: [] }
//= { b: 3, n: null } { b: 3, n: null } { b: 3, n: null } [{ a: { b: 3, n: null }, z: 1 }] {"a":{"b":3,"n":null},"z":1}
//= null
//= e m 2 none none

//# `in` on a JsonObject, on a JsonValue and on a Record
const v: unknown = JSON.parse('{"a":1,"u":null}'), r: Record<string, number> = { a: 1 };
if (typeof v === "object" && v !== null) console.log("a" in v, "b" in v);
if (typeof v === "object" && v !== null && !Array.isArray(v) && "u" in v) console.log(v["u"], "a" in r, "b" in r);
//= true false
//= null true false

//# alone The in operator includes inherited JSON object members
function has(r: JsonValue, key: string) { return typeof r === "object" && r !== null && key in r; }
console.log(has([], "toString"), has({}, "toString"), has([], "map"), has({}, "map"));
console.log(Object.hasOwn([], "map"), Object.hasOwn([], "toString"));
//= true true true false
//= false false

//# level 2 Refused for accessing an object through `any` or `unknown` — an unknown, an object and a JsonValue are asserted to a dictionary of unknown values, which is tested
const u: unknown = JSON.parse('{"a":1}'), j = JSON.parse('{"a":[2]}');
const o = u as Record<string, unknown>; o["b"] = [2];
console.log(JSON.stringify(u), Object.keys(o), (j as { [k: string]: unknown })["a"]);
if (typeof u === "object" && u !== null) console.log((u as Record<string, unknown>)["a"], (u as Record<string, unknown>)["c"]);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 2 Refused for accessing an object through `any` or `unknown` — an object with declared members is no dictionary
const u: unknown = { a: 1 }; const o = u as Record<string, unknown>; console.log(o["a"]);
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 2 Refused for asserting an object type without a distinguishing tag — a Map is no dictionary, although it is stored as one is
const u: object = new Map<string, unknown>([["a", 1]]); const o = u as Record<string, unknown>; console.log(o["a"]);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# Map entries are not named properties.
const m: unknown = new Map<string, unknown>([["a", 1]]); if (typeof m === "object" && m !== null) console.log("a" in m);
//= false

//# a spread of an object whose members were only tested would lose the others
const v: unknown = JSON.parse('{"a":1,"b":2}'); if (typeof v === "object" && v !== null && "a" in v) console.log({ ...v });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# a rest of an object whose members were only tested would lose the others
const v: unknown = JSON.parse('{"a":1,"b":2}'); if (typeof v === "object" && v !== null && "a" in v) { const { a, ...rest } = v; console.log(a, rest); }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
