//# level 4 A dictionary spread needs known source keys
const f = (t: { a: number } | { b: number }): Record<string, unknown> => ({ x: 1, ...t });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 copying undefined creates an own key that JSON omits
function set(v: JsonValue | undefined): string {
    const o: JsonObject = { a: 1, b: 2, c: v };
    o.a = v; [o.b] = [v]; ({ x: o.e } = { x: v }); o["f"] ??= v;
    return JSON.stringify(o);
}
console.log(set(null), set(undefined), set([null]));
function copy(p: JsonObject): JsonObject { const o: JsonObject = {}; o.a = p.a; o.b = p.b; return o; }
console.log(JSON.stringify(copy({ a: null })), Object.hasOwn(copy({ a: null }), "b"));
function made(v: string | null | undefined): JsonObject { return { v }; }
console.log(JSON.stringify(made(null)), JSON.stringify(made(undefined)), JSON.stringify(made("s")));
function from(p: [string, JsonValue | undefined][]): JsonObject { return Object.fromEntries(p); }
console.log(JSON.stringify(from([["a", null], ["b", undefined], ["c", 1], ["c", undefined], ["d", 2]])));
const u: number | null | undefined = [1, null, undefined][made(null).v === null ? 1 : 0];
const direct: JsonObject = Object.fromEntries([["n", u], ["m", made(undefined).v], ["k", 3]]);
console.log(JSON.stringify(direct), Object.keys(direct).length);
const plain: Record<string, number | null | undefined> = Object.fromEntries<number | null | undefined>([["a", null], ["b", undefined]]);
console.log(Object.keys(plain).length, plain.a, plain.b);
//= {"a":null,"b":null,"c":null,"e":null,"f":null} {} {"a":[null],"b":[null],"c":[null],"e":[null],"f":[null]}
//= {"a":null} true
//= {"v":null} {} {"v":"s"}
//= {"a":null,"d":2}
//= {"n":null,"k":3} 3
//= 2 null undefined

//# level 4 Object.keys includes undefined members that serialization omits
function text(s: string): string | undefined { return s === "" ? undefined : s; }
const some = text("x"), none = text("");
const o: JsonObject = { a: 1, some, none, nil: null, gone: undefined, inner: { none, list: [null] } };
console.log(JSON.stringify(o), Object.keys(o).length, Object.hasOwn(o, "none"));
o.a = undefined;
o["b"] = none;
o.c = some;
o.some = null;
console.log(JSON.stringify(o));
o.c = none;
o.d ??= none;
[o.nil, o["e"]] = [none, some];
({ x: o.f, y: o.some } = { x: some, y: none });
console.log(JSON.stringify(o));
const v: JsonValue = { none, some };
console.log(JSON.stringify(v));
const copy: JsonObject = {};
for (const key of Object.keys(o)) copy[key] = o[key] ?? null;
console.log(JSON.stringify(copy));
const key = "a" + "";
const twice: JsonObject = { a: 1, [key]: none };
console.log(JSON.stringify(twice));
const members: Record<string, JsonValue | undefined> = { none, some };
console.log(JSON.stringify(members), members.other == null);
//= {"a":1,"some":"x","nil":null,"inner":{"list":[null]}} 6 true
//= {"some":null,"nil":null,"inner":{"list":[null]},"c":"x"}
//= {"inner":{"list":[null]},"e":"x","f":"x"}
//= {"some":"x"}
//= {"a":null,"some":null,"none":null,"nil":null,"gone":null,"inner":{"list":[null]},"b":null,"c":null,"d":null,"e":"x","f":"x"}
//= {}
//= {"some":"x"} true

//# dictionary read, a json objects missing member is undefined
function count(text: string): number {
    const parsed: unknown = JSON.parse(text);
    if (parsed === null || typeof parsed !== "object" || Array.isArray(parsed)) return -1;
    const value = "n" in parsed ? parsed : { n: undefined };
    const { n } = value;
    console.log(typeof value["n"] === "number", typeof n === "number", value.n == null);
    return typeof value["n"] === "number" ? value["n"] : 0;
}
console.log(count("{\"n\":3}"), count("{}"), count("[]"));
//= true true false
//= false false true
//= 3 0 -1

//# alone dictionary read, a missing key is undefined where the value type includes it
const counts: Record<string, number | undefined> = {};
for (const word of ["a", "b", "a"]) counts[word] = (counts[word] ?? 0) + 1;
console.log(counts.a, counts.b, counts.c, counts["d"] === undefined);
const groups: { [key: string]: string[] | undefined } = {};
for (const name of ["ann", "bob", "al"]) (groups[name.slice(0, 1)] ??= []).push(name);
console.log(groups.a?.join(), groups.b?.join(), groups.c?.join());
const both: Record<string, string | null | undefined> = { n: null };
console.log(both.missing == null);
const open: Record<string, unknown> = { a: 1 };
console.log(open.missing == null, open.a == null);
function find<T>(d: Record<string, T | undefined>, key: string): T | undefined { return d[key]; }
console.log(find(counts, "a"), find(counts, "z"));
const { a, z } = counts;
console.log(a, z);
//= 2 1 undefined true
//= ann,al bob undefined
//= true
//= true false
//= 2 undefined
//= 2 undefined

//# A missing key gives undefined when the type argument includes it.
function f<T>(d: Record<string, T>, k: string): T { return d[k]; } console.log(f<string | undefined>({ a: 'x' }, 'b'));
//= undefined

//# level 3 dictionary read, a missing key traps where the type says the value is present
const d: Record<string, number> = { a: 1 }; const k = 'b' + '';
let b = 0; ({ b } = d); console.log(b);
//^ trap TypeMismatch: main.ts:2:15: KeyPresent

//# level 3 alone dictionary read, a present key reads as its value type
const d: Record<string, number> = { zero: 0, one: 1 };
const n: number = d["zero"] + d.one;
d.one += 4;
d["one"]++;
console.log(n, d.one, Object.hasOwn(d, "two") ? d.two : -1);
const { one, three = 3 } = d;
console.log(one, three);
const nullable: Record<string, string | null> = { a: null, b: "x" };
console.log(nullable.a === null, nullable.b ?? "null");
const json: JsonValue = { a: null, b: [1] };
if (json !== null && typeof json === "object" && !Array.isArray(json)) console.log(json.a == null, JSON.stringify(json.b ?? null));
function get<T>(from: Record<string, T>, key: string): T { return from[key]; }
console.log(get(d, "one"), get({ s: "text" }, "s"));
const maybe = [d, undefined];
for (const each of maybe) console.log(each?.zero, each?.["one"].toFixed(1));
//= 1 6 -1
//= 6 3
//= true x
//= true [1]
//= 6 text
//= 0 6.0
//= undefined undefined

//# alone dictionary read, a programs json alias is json
type J = null | boolean | number | string | J[] | { [key: string]: J | undefined };
const j: J = [1, { a: null, c: 1 }];
const v: JsonValue = j;
const text = (value: JsonValue): string => JSON.stringify(value);
const js: J[] = [2];
if (Array.isArray(v)) {
    v.push({ x: 1 });
    const o = v[1];
    if (o !== null && typeof o === "object" && !Array.isArray(o)) { o.b = 2; o.a = undefined; }
}
console.log(JSON.stringify(j), text(js), text({ a: js }));
//= [1,{"c":1,"b":2},{"x":1}] [2] {"a":[2]}

//# a dictionary that holds no undefined is not written through JsonValue
type J = null | boolean | number | string | J[] | { [key: string]: J };
const j: J = { a: 1 };
const v: JsonValue = j;
if (v !== null && typeof v === "object" && !Array.isArray(v)) v.a = undefined;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ [key: string]: J; }' and the destination is 'JsonValue'. Write through the original type or make a separate copy.

//# level 3 alone dictionary read, an assignment pattern reads entries by key
const d: Record<string, number> = { a: 1, size: 70, length: 80 };
const o = { n: 0 };
let a = 0, size = 0, length = 0, b = 0, c = 0;
({ a, size, length, b = 5, c: c = 6, "a": o.n } = d);
console.log(a, size, length, b, c, o.n);
const { size: bound } = d;
console.log(bound);
const nested: Record<string, Record<string, number>> = { row: { size: 9 } };
({ row: { size, b = 8 } } = nested);
console.log(size, b);
const open: Record<string, number | undefined> = { a: 2 };
let x: number | undefined = 0, y: number | undefined = 0;
({ a: x, size: y } = open);
console.log(x, y);
for ({ a } of [d, { a: 3 }] as Record<string, number>[]) console.log(a);
const m = new Map([["a", 1], ["b", 2]]);
({ size } = m);
console.log(size);
//= 1 70 80 5 6 1
//= 70
//= 9 8
//= 2 undefined
//= 1
//= 3
//= 2

//# level 4 explicit undefined stays present in a JSON object
interface Options { x?: number; y?: string }
const given = { x: undefined, y: "b" };
const all: Options = { ...{ x: 1, y: "a" }, ...given };
console.log("x" in given, "x" in all, all.x, all.y);
const o: JsonObject = { x: all.x, y: all.y };
console.log("x" in given, Object.hasOwn(o, "x"), Object.hasOwn(o, "y"), JSON.stringify(o));
const back: Options = { x: typeof o["x"] === "number" ? o["x"] : undefined };
console.log("x" in back, "y" in back);
function put(s: TemplateStringsArray, v: number | undefined): void { if (s.length === 0) throw new Error("missing key"); o[s[0]] = v; }
put`x${3}`;
put`y${undefined}`;
console.log(JSON.stringify(o));
//= true true undefined b
//= true true true {"y":"b"}
//= true false
//= {"x":3}

//# alone dictionary read, stringify tells null from undefined
function f(x: number | null | undefined, y: number[] | null | undefined, z?: string): string {
    const o = { x, y, z, n: 1 };
    return JSON.stringify({ x, y, z, in: { x } }) + " " + JSON.stringify(o) + " " + JSON.stringify([x, y, z]);
}
console.log(f(null, null));
console.log(f(undefined, undefined, "s"));
console.log(f(1, [2]));
const d: Record<string, number | null | undefined> = { a: null, b: undefined, c: 1 };
const l: Record<string, number[] | null | undefined> = { a: null, b: undefined, c: [1] };
console.log(JSON.stringify(d), JSON.stringify(l), JSON.stringify([d, l]));
//= {"x":null,"y":null,"in":{"x":null}} {"x":null,"y":null,"n":1} [null,null,null]
//= {"z":"s","in":{}} {"z":"s","n":1} [null,null,"s"]
//= {"x":1,"y":[2],"in":{"x":1}} {"x":1,"y":[2],"n":1} [1,[2],null]
//= {"a":null,"c":1} {"a":null,"c":[1]} [{"a":null,"c":1},{"a":null,"c":[1]}]

//# level 2 Refused for deleting a property with `delete` — library and values, a read after a delete is still checked
class Box { constructor(public n: number) {} }
const d: Record<string, Box> = { a: new Box(1) };
const k = "a";
if (Object.hasOwn(d, k)) {
    delete d[k];
    const box: Box = d[k];
    console.log("unreachable", box.n);
}
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 3 alone library and values, array iteration reads the live source once and makes fresh pairs
const xs = ["a", "b"];
let reads = 0;
function source(): string[] { reads++; return xs; }
for (const [i, x] of source().entries()) {
  if (i === 0) xs.push("c");
  console.log(i, x);
}
const pairs = [...xs.entries()];
pairs[0][1] = "copy";
console.log(reads, xs[0], pairs[0][1]);
const labels = Array.from(xs.entries(), ([i, x]) => {
  if (i === 0) xs.push("d");
  return i + x;
});
console.log(labels.join(",") + " " + Array.from(xs.keys()).join(",") + " " + [...xs.values()].join(","));
//= 0 a
//= 1 b
//= 2 c
//= 1 a copy
//= 0a,1b,2c,3d 0,1,2,3 a,b,c,d

//# library and values, array search and copy
const a = [2, 1, 2, 3];
console.log(a.findLastIndex(x => x === 2), a.toReversed().join(""), a.toSorted((x,y) => x-y).join(""));
console.log(`${a.toSpliced(1, 2, 9).join("")} ${a.with(-1, 4).join("")} ${a.copyWithin(1, 0, 3).join("")}`);
//= 2 3212 1223
//= 293 2124 2212

//# library and values, closed generic keys use the constraint view
interface Pair { left: number; right: number }
function pick<T extends Pair, K extends keyof T>(p: T, k: K): T[K] { return p[k]; }
const pair = { left: 2, right: 9 };
console.log(pick(pair, "right"), pick(pair, "left"));
function direct<T extends Pair>(p: T, k: keyof T): T[keyof T] { return p[k]; }
function fixed<K extends keyof Pair>(p: Pair, k: K): Pair[K] { return p[k]; }
console.log(direct(pair, "left"), fixed(pair, "right"));
function write<T extends Pair, K extends keyof T>(p: T, k: K, v: T[K]) { p[k] = v; }
write(pair, "right", 7);
console.log(pair.right);
interface Mixed { n: number; s: string }
function read<T extends Mixed, K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
const mixed = { n: 4, s: "name" };
console.log(read(mixed, "n") + 1, read(mixed, "s").length);
class Reader<T extends Mixed> {
  pick<K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
}
const reader = new Reader<Mixed>();
console.log(reader.pick(mixed, "n") + 2, reader.pick(mixed, "s").length);
//= 9 2
//= 2 9
//= 7
//= 5 4
//= 6 4

//# library and values, closed keys choose only candidate slots and evaluate operands once
type Row = { x: number; y: number; label: string; extra?: string };
const row: Row = { x: 1, y: 4, label: "hi" };
const keys: (keyof Row)[] = ["label", "x", "extra"];
for (const key of keys) console.log(`${key} ${key in row} ${row[key]}`);
let calls = "";
function target(): Row { calls += "t"; return row; }
function key(): "x" | "y" { calls += "k"; return "y"; }
function rhs(): number { calls += "r"; return 2; }
target()[key()] += rhs();
console.log(target()[key()]++, ++target()[key()], calls, row.y);
function narrowed(k: string) {
  if (k === "x" || k === "label") console.log(row[k]);
}
narrowed("label");
class Box { x = 1; get y(): number { return this.x; } set y(n: number) { this.x = n; } }
function edit(b: Box, k: keyof Box) { b[k]++; return b[k]; }
console.log(edit(new Box(), "y"));
//= label true hi
//= x true 1
//= extra false undefined
//= 6 8 tkrtktk 8
//= hi
//= 2

//# library and values, closed keys on a union use the selected receivers slots
interface A {kind: "a"; x: number; y: string}
interface B {kind: "b"; x: number; y: number}
function edit(t: A | B, k: "x" | "y") { t["x"]++; console.log(t[k]); }
const a: A = {kind: "a", x: 1, y: "hello"};
const b: B = {kind: "b", x: 2, y: 3};
edit(a, "y"); edit(b, "x");
//= hello
//= 3

//# level 3 library and values, collection element copies
const xs = [2, 3, 2];
const ys = Array.from<number | string>(xs);
ys[0] = "x";
const values = new Set<number | string>(xs);
console.log(`${ys.join(",")} ${[...values].join(",")} ${xs[0]}`);
//= x,3,2 2,3 2

//# library and values, computed dictionary keys
const trace: string[] = [];
function key(): string { trace.push("key"); return "a"; }
function value(): number { trace.push("value"); return 3; }
const d: Record<string, number> = { a: 1, b: 2, [key()]: value() };
for (const [k, v] of Object.entries(d)) console.log(`${k} ${v}`);
console.log(trace.join(","));
//= a 3
//= b 2
//= key,value

//# library and values, conversion values are unary and keep their identity
const number = Number, text = String, bool = Boolean;
const values: (number | boolean | string)[] = [false, 3, " 4 "];
console.log(values.map(number).join(","));
console.log(values.map(text).join(","));
console.log([0, -1, NaN, 2].map(bool).join(","));
console.log(["", "0"].map(Boolean).join(","));
console.log(number === Number, text === String, bool === Boolean);
console.log(number(true), bool(undefined), text(11));
class Word { toString(): string { return "word"; } }
console.log(text(new Word()));
class Other { toString(): string { return "other"; } }
console.log([new Other()].map(String).join(","));
//= 0,3,4
//= false,3, 4 
//= false,true,false,true
//= false,true
//= true true true
//= 1 false 11
//= word
//= other

//# library and values, map defaults
const m = new Map<string, number>();
function compute(k: string): number { m.set(k, 9); return 4; }
console.log(m.getOrInsertComputed("x", compute), m.getOrInsert("x", 2), m.size);
//= 4 4 1

//# level 3 library and values, map from generic pairs uses the stamped positions
function build<T>(pairs: readonly (readonly [string, T])[]): Map<string, T> {
  return new Map(pairs);
}
function index<T>(xs: readonly T[]): Map<number, T> { return new Map(xs.entries()); }
function buildOne<T>(x: T): T { return build<T>([["x", x]]).get("x")!; }
console.log(buildOne<string>("text") + " " + buildOne<number>(17));
console.log(index(["a", "b"]).get(1));
//= text 17
//= b

//# library and values, object has own evaluates the dictionary then the key once
interface Box { n: number }
function dictionary(): Record<string, Box> { console.log("dictionary"); return { k: { n: 1 } }; }
function key(): string { console.log("key"); return "k"; }
function has<T>(d: Record<string, T>, k: string): boolean { return Object.hasOwn(d, k); }
console.log(Object.hasOwn(dictionary(), key()), has({ a: "x" }, "a"), has({ a: true }, "b"));
console.log(Object.hasOwn(dictionary(), await Promise.resolve("z")));
const json: JsonObject = { a: null };
console.log(Object.hasOwn(json, "a"), Object.hasOwn(json, "b"));
//= dictionary
//= key
//= true true false
//= dictionary
//= false
//= true false

//# level 3 library and values, pair arrays and iterables build maps with checked views
interface Named { name: string; }
interface Page { name: string; url: string; }
const pages: Page[] = [{name: "first", url: "a"}, {name: "other", url: "b"}, {name: "last", url: "a"}];
const pairs: readonly (readonly [string, Page])[] = pages.map(p => [p.url, p] as const);
const inferred = new Map(pairs);
const views = new Map<string, Named>(pairs.values());
console.log([...inferred.keys()].join(",") + " " + inferred.get("a")!.url);
console.log(views.get("a")!.name + " " + views.size);
pages[2].name = "changed";
console.log(views.get("a")!.name);
const optional: [string, Page | null][] = [["present", pages[2]], ["missing", null]];
const named = new Map<string, Named | null>(optional);
console.log(named.get("missing") == null, named.get("present")!.name);
const fixed = [["one", 1], ["two", 2]] as const;
console.log(new Map(fixed).get("two"));
const mixed: (readonly [string, string] | readonly [string, number])[] = [["s", "word"], ["n", 3]];
const table = new Map<string, string | number>(mixed);
console.log(table.get("s") + ":" + table.get("n"));
const numbered = new Map(pages.entries());
console.log(numbered.get(1)!.name);
const stored = new Set(pairs);
console.log(new Map(stored).get("b")!.name);
console.log(new Map([pairs[1]]).get("b")!.name);
//= a,b a
//= last 2
//= changed
//= true changed
//= 2
//= word:3
//= other
//= other
//= other

//# level 3 library and values, readonly and nested array entries keep their generic positions
class Rows<T> {
  last(xs: readonly T[]): T {
    const pairs = [...xs.entries()];
    const more = Array.from(xs.entries());
    for (const [i, x] of xs.entries()) {
      if (i === 1) return x;
    }
    return more[pairs[0][0]][1];
  }
}
const rows = new Rows<number[]>();
console.log(rows.last([[1], [3, 5]]).join(","));
console.log(new Rows<string>().last(["only"]));
console.log(new Rows<number | null>().last([null]) === null);
const nested = [["a"], ["b"]];
for (const [i, [s]] of nested.entries()) console.log(i, s);
let i = 0, s = "";
for ([i, [s]] of nested.entries()) console.log(i, s);
//= 3,5
//= only
//= true
//= 0 a
//= 1 b
//= 0 a
//= 1 b

//# library and values, readonly views of primitive literal arrays keep their storage
const xs: (0 | 1)[] = [0, 1];
const view: readonly number[] = xs;
xs[0] = 1;
console.log(view.join(","));
//= 1,1

//# alone library and values, static method values share identity across files
import * as math from "./math.ts";
console.log(math.Ops.twice === math.saved, math.saved(4));
//@ math.ts
export class Ops { static twice(x: number): number { return x * 2; } }
export const saved = Ops.twice;
//= true 8

//# library and values, stored conversions write what a direct call writes
class Word { toString(): string { return "word"; } }
class Box<T> { value: T; constructor(x: T) { this.value = x; } toString(): string { return "box"; } }
const held = { text: String, number: Number };
function apply(text: typeof String, number: NumberConstructor, x: string | null): string { return text(number("4")) + text(x); }
function bounded<T extends typeof String>(text: T): string { return text(new Word()); }
const maybe: typeof String | undefined = String;
console.log(held.text(new Word()), held.number("3"), [String][0](new Box(1)));
console.log(apply(String, Number, null), bounded(String), maybe?.(new Error("m")));
let text = String;
text = globalThis.String;
console.log(text(undefined), text(null), text === String);
//= word 3 box
//= 4null word Error: m
//= undefined null true

//# library and values, stored entry mapper
const m = new Map<string, number>([["a", 4]]);
const fn = (entry: [string, number], index: number): string => {
    if (index === 0) m.set("b", 8);
    entry[1] += index;
    return entry[0] + entry[1];
};
console.log(`${Array.from(m, fn).join(",")} ${m.get("b")}`);
//= a4,b9 8

//# library and values, string values use declared text and generic arguments
const text = String;
class Optional { toString(n = 3): string { return String(n); } }
class Field { toString = (): string => "field"; }
const literal = { x: 1, toString: (): string => "literal" };
class Box<T> { value: T; constructor(x: T) { this.value = x; } toString(): string { return "box"; } }
console.log([new Optional()].map(text).join());
console.log(text(new Field()));
console.log([literal].map(String).join());
console.log(text(new Box(1)));
console.log([new Box("x")].map(text).join());
function show<T extends number | string>(xs: T[]) { return xs.map(String).join(","); }
console.log(show([2, 3]));
//= 3
//= field
//= literal
//= box
//= box
//= 2,3

//# library sweep, a constrained parameter has its constraints methods
function show(x: unknown): string {
  if (x === undefined) return "undefined";
  if (x === null) return "null";
  if (typeof x === "string") return "'" + x + "'";
  if (typeof x === "number") return x === 0 && 1 / x < 0 ? "-0" : "" + x;
  if (typeof x === "boolean") return x ? "true" : "false";
  if (typeof x === "bigint") return x.toString() + "n";
  if (Array.isArray(x)) return "[" + [...x].map(y => show(y)).join() + "]";
  return "object";
}
const text = <T extends string>(x: T) => [x.toUpperCase(), x.at(1), x.split('b'), x.slice(1), x.indexOf('c'), x.toString(), x.match(/b(c)/)?.at(1)];
function maybe<T extends string>(x?: T) { return x?.padEnd(3, '-'); }
const number = <T extends number>(x: T) => [x.toFixed(1), x.toString(2), x.toPrecision(1)];
const big = <T extends bigint>(x: T) => x.toString();
const date = <T extends Date>(x: T) => [x.toISOString(), x.getTime(), x.getUTCDate()];
const joined = <T extends (number | undefined)[]>(x: T) => x.join('-');
class P { toString() { return 'p'; } }
function texts<T extends readonly (P | number | undefined)[]>(x: T) { return x.join('+'); }
function written<T extends (string | null)[]>(x: T) { x.push('c'); return x.join(); }
function named<T extends P[]>(x: T) { return x.join(); }
const picked = <T extends unknown[]>(x: T) => x.filter(y => typeof y === 'string');
const flat = <T extends number[][]>(x: T) => x.flat();
const either = <T extends 'ab' | 'cd'>(x: T) => x.codePointAt(0);
function row0(): unknown { return text<string>('abc'); }
console.log(0, show(row0()));
function row1(): unknown { return [maybe<string>('a'), maybe<string>()]; }
console.log(1, show(row1()));
function row2(): unknown { return number<number>(2); }
console.log(2, show(row2()));
function row3(): unknown { return big<bigint>(3n); }
console.log(3, show(row3()));
function row4(): unknown { return date<Date>(new Date(0)); }
console.log(4, show(row4()));
function row5(): unknown { return joined<(number | undefined)[]>([1, undefined, 0]); }
console.log(5, show(row5()));
function row6(): unknown { return [texts<(P | number)[]>([1, new P()]), texts([2]), texts([undefined, new P()])]; }
console.log(6, show(row6()));
function row7(): unknown { return written<(string | null)[]>(['a', null]); }
console.log(7, show(row7()));
function row8(): unknown { return named([new P(), new P()]); }
console.log(8, show(row8()));
function row9(): unknown { return picked<unknown[]>([1, 'a']); }
console.log(9, show(row9()));
function row10(): unknown { return flat([[1], [2]]); }
console.log(10, show(row10()));
function row11(): unknown { return either('cd'); }
console.log(11, show(row11()));
//= 0 ['ABC','b',['a','c'],'bc',2,'abc','c']
//= 1 ['a--',undefined]
//= 2 ['2.0','10','2']
//= 3 '3'
//= 4 ['1970-01-01T00:00:00.000Z',0,1]
//= 5 '1--0'
//= 6 ['1+p','2','+p']
//= 7 'a,,c'
//= 8 'p,p'
//= 9 ['a']
//= 10 [1,2]
//= 11 99

//# level 3 library sweep, a message says what to write
const a = [1, 2, 3]; console.log(a.find(x => { a.length = 1; return x > 5; }));
//^ trap InvalidArray: The callback made the array shorter, so the next element is gone. Walk a copy, as in '[...a]'.

//# Array.from treats negative length as zero.
console.log(Array.from({ length: -1 }, (_, i) => i).length);
//= 0

//# library sweep, an empty literal fills a typed array
function show(x: unknown): string {
  if (x === undefined) return "undefined";
  if (x === null) return "null";
  if (typeof x === "string") return "'" + x + "'";
  if (typeof x === "number") return x === 0 && 1 / x < 0 ? "-0" : "" + x;
  if (typeof x === "boolean") return x ? "true" : "false";
  if (typeof x === "bigint") return x.toString() + "n";
  if (Array.isArray(x)) return "[" + [...x].map(y => show(y)).join() + "]";
  return "object";
}

function row0(): unknown { return new Int8Array([]).length; }
console.log(0, show(row0()));
function row1(): unknown { return new BigInt64Array([]).length; }
console.log(1, show(row1()));
function row2(): unknown { return Float64Array.from([]).length; }
console.log(2, show(row2()));
function row3(): unknown { return Uint8Array.from([], x => x).length; }
console.log(3, show(row3()));
function row4(): unknown { const a = new Uint8Array(2); a.set([], 1); return a.join(); }
console.log(4, show(row4()));
//= 0 0
//= 1 0
//= 2 0
//= 3 0
//= 4 '0,0'

//# library sweep, array methods work in an optional chain
function show(x: unknown): string {
  if (x === undefined) return "undefined";
  if (x === null) return "null";
  if (typeof x === "string") return "'" + x + "'";
  if (typeof x === "number") return x === 0 && 1 / x < 0 ? "-0" : "" + x;
  if (typeof x === "boolean") return x ? "true" : "false";
  if (typeof x === "bigint") return x.toString() + "n";
  if (Array.isArray(x)) return "[" + [...x].map(y => show(y)).join() + "]";
  return "object";
}
const some = <T>(x: T): T | undefined => [x].at(0);
const none = <T>(x: T): T | undefined => [x].at(1);
function row0(): unknown { return some([3, 1, 2])?.filter(x => x > 1); }
console.log(0, show(row0()));
function row1(): unknown { return none([3, 1, 2])?.filter(x => x > 1); }
console.log(1, show(row1()));
function row2(): unknown { return some([3, 1, 2])?.map(x => x + 1).filter(x => x > 2); }
console.log(2, show(row2()));
function row3(): unknown { return some([1, undefined, 2])?.filter(x => x !== undefined); }
console.log(3, show(row3()));
function row4(): unknown { return some<unknown[]>([3, 'a'])?.filter(x => typeof x === 'string'); }
console.log(4, show(row4()));
function row5(): unknown { return some([[1], [2, 3]])?.flat(); }
console.log(5, show(row5()));
function row6(): unknown { return some([1, 2])?.flat(); }
console.log(6, show(row6()));
function row7(): unknown { return some([1, 2])?.flatMap(x => [x, x]); }
console.log(7, show(row7()));
function row8(): unknown { return some([1, 2])?.flatMap(x => x + 1); }
console.log(8, show(row8()));
function row9(): unknown { return none([1, 2])?.flatMap(x => [x, x]); }
console.log(9, show(row9()));
function row10(): unknown { return some([1, undefined, 0])?.join('-'); }
console.log(10, show(row10()));
function row11(): unknown { return some<(string | number)[]>(['a', 2])?.join(); }
console.log(11, show(row11()));
function row12(): unknown { return some(['b', 'a'])?.sort(); }
console.log(12, show(row12()));
function row13(): unknown { return new Map([[1, [2, 1]]]).get(1)?.toSorted((x, y) => x - y).filter(x => x > 1); }
console.log(13, show(row13()));
//= 0 [3,2]
//= 1 undefined
//= 2 [4,3]
//= 3 [1,2]
//= 4 ['a']
//= 5 [1,2,3]
//= 6 [1,2]
//= 7 [1,1,2,2]
//= 8 [2,3]
//= 9 undefined
//= 10 '1--0'
//= 11 'a,2'
//= 12 ['a','b']
//= 13 [2]

//# level 3 library sweep, sort keeps its elements
function show(x: unknown): string {
  if (x === undefined) return "undefined";
  if (x === null) return "null";
  if (typeof x === "string") return "'" + x + "'";
  if (typeof x === "number") return x === 0 && 1 / x < 0 ? "-0" : "" + x;
  if (typeof x === "boolean") return x ? "true" : "false";
  if (typeof x === "bigint") return x.toString() + "n";
  if (Array.isArray(x)) return "[" + [...x].map(y => show(y)).join() + "]";
  return "object";
}
function sorted<T>(xs: T[], order: (x: T, y: T) => number): T[] { return xs.sort(order); }
const count = (x: number | null | undefined): number => x ?? -1;
function row0(): unknown { const a = [4, 2, 3, 1]; a.sort((x, y) => { a[0] = 7; return x - y; }); return a; }
console.log(0, show(row0()));
function row1(): unknown { const a = [4, 2, 3, 1]; a.sort((x, y) => { a.reverse(); return x - y; }); return a; }
console.log(1, show(row1()));
function row2(): unknown { const a = [4, 2, 3, 1]; let n = 0; a.sort((x, y) => { if (n++ === 0) a.unshift(9); return x - y; }); return a; }
console.log(2, show(row2()));
function row3(): unknown { const a = [4, 2, 3, 1]; let n = 0; a.sort((x, y) => { if (n++ === 0) a.push(9); return x - y; }); return a; }
console.log(3, show(row3()));
function row4(): unknown { const a = [4, 2, 3, 1]; a.sort((x, y) => { a.length = 0; return x - y; }); return a; }
console.log(4, show(row4()));
function row5(): unknown { const a = [2, 1, 3]; let n = 0; try { a.sort((x, y) => { if (n++ === 1) throw new Error('x'); return x - y; }); } catch { } return a; }
console.log(5, show(row5()));
function row6(): unknown { const a = [2, 1]; return a.sort((x, y) => x - y) === a; }
console.log(6, show(row6()));
function row7(): unknown { const a: (number | undefined)[] = [undefined, 0, 2]; return a.sort((x, y) => count(x) - count(y)); }
console.log(7, show(row7()));
function row8(): unknown { const a: (number | undefined)[] = [3, undefined, 1, undefined, 2]; return a.toSorted((x, y) => count(y) - count(x)); }
console.log(8, show(row8()));
function row9(): unknown { const a: (number | undefined)[] = [undefined, 1]; let seen = 0; a.sort(() => { seen++; return 0; }); return [seen, a]; }
console.log(9, show(row9()));
function row10(): unknown { const a: (number | null | undefined)[] = [undefined, 1, null, 2]; return a.sort((x, y) => count(x) - count(y)); }
console.log(10, show(row10()));
function row11(): unknown { const a: (string | undefined)[] = ['b', undefined, 'a']; return a.sort((x, y) => x === undefined || y === undefined ? 0 : x < y ? -1 : 1); }
console.log(11, show(row11()));
function row12(): unknown { return sorted<number | undefined>([undefined, 2, undefined, 1], (x, y) => count(x) - count(y)); }
console.log(12, show(row12()));
function row13(): unknown { return sorted([2, 1], (x, y) => x - y); }
console.log(13, show(row13()));
//= 0 [1,2,3,4]
//= 1 [1,2,3,4]
//= 2 [1,2,3,4,1]
//= 3 [1,2,3,4,9]
//= 4 [1,2,3,4]
//= 5 [2,1,3]
//= 6 true
//= 7 [0,2,undefined]
//= 8 [3,2,1,undefined,undefined]
//= 9 [0,[1,undefined]]
//= 10 [null,1,2,undefined]
//= 11 ['a','b',undefined]
//= 12 [1,2,undefined,undefined]
//= 13 [1,2]

//# level 4 A computed numeric key becomes text in a string dictionary
const d: Record<string, number> = { [42]: 1 };
console.log(Object.keys(d).join());
//= 42

//# level 4 A lookup by a numeric key still needs a presence proof
const key = (): string | number => 1, table: Record<string, number> = {};
console.log(table[key()]);
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 3 A required key missing from a dictionary traps at the read
const key = (): string | number => 1, table: Record<string, number> = {};
console.log(table[key()]);
//^ trap TypeMismatch: main.ts:2:13: KeyPresent

//# level 4 Calling a method declared beside an index signature needs a method receiver
function take(d: { [key: string]: () => number; size(): number }): void { console.log(d.size()); }
take({ size: () => 2 });
//! = Caldril cannot yet compile a method on another kind of value. Call the method directly on a receiver with a declared type.

//# level 4 A predicate cannot establish a missing dictionary member without proof
interface Mixed { [key: string]: number; size: number } function isMixed(d: Record<string, number>): d is Mixed { return true; }
const d: Record<string, number> = {};
if (isMixed(d)) console.log(d.size + 1);
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# level 4 Reading object values may widen their element type
const d: Record<string, number> = { a: 1 };
console.log(Object.values<number | string>(d).join());
//= 1

//# level 4 An assertion cannot establish an unchecked dictionary shape
interface Mixed { [key: string]: number; size: number } function asMixed(d: Record<string, number>) { return d as Mixed; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 4 A readonly named entry can be read through its declared type
function take(d: { [key: string]: number; readonly size: number }): void { console.log(d.size); }
take({ size: 2 });
//= 2

//# level 4 A dynamic dictionary key cannot write a readonly name
function take(d: { [key: string]: number; readonly size: number }): void { const k: string = "size"; d[k] = 3; console.log(d.size); }
take({ size: 2 });
//! Writing by a key that can select the protected member 'size' is not in Caldril at level 4. Use a known writable key and a value allowed by that member, or store the dictionary separately.

//# property 'size' is missing in type '{ other
const counts: { [key: string]: number; size: number } = { other: 3 };
//! TS2741

//# type 'string' is not assignable to type 'number'
const counts: { [key: string]: number; size: number } = { size: 'wrong' };
//! TS2322

//# level 3 inference difference, a wider inference is only a representation
interface Row { name: string; from: string | undefined }
const counts: Record<string, number> = { a: 1 };
const n = counts["a"];
console.log(`${n}`);
const rows: Row[] = ["x", "y"].map(name => ({ name, from: undefined }));
rows[0].from = "z";
console.log(rows.map(r => r.name + (r.from ?? "-")).join());
const mixed = [];
mixed.push(1);
mixed.push("two");
console.log(`${mixed.length}`);
function both<T>(value: T | null | undefined, other: T): T {
  if (value === null || value === undefined) return other;
  return value;
}
function present<T>(value: T | null | undefined): boolean { return value !== null && value !== undefined; }
console.log(`${both<number>(undefined, 4)} ${both<number>(3, 4)} ${present<number>(null)}`);
//= 1
//= xz,y-
//= 2
//= 4 3 false

//# open dictionary project, named and computed access share entries
interface Base<T> { [key: string]: T } interface Counts extends Base<number> { size: number }
function replace(d: Counts, key: string): void { d[key] = 5; }
const counts: Counts = { extra: 1, size: 2 };
replace(counts, "size");
console.log(counts.size, counts["size"], !Object.hasOwn(counts, "missing"));
counts.size = 7;
for (const [key, value] of Object.entries(counts)) console.log(key, value);
//= 5 5 true
//= extra 1
//= size 7

//# level 3 open dictionary project, named and computed access share entries
type Counts = { [key: string]: number }
function replace(d: Counts, key: string): void { d[key] = 5; }
const counts: Counts = { extra: 1, size: 2 };
replace(counts, "size");
console.log(counts.size, counts["size"], !Object.hasOwn(counts, "missing"));
counts.size = 7;
for (const [key, value] of Object.entries(counts)) console.log(key, value);
//= 5 5 true
//= extra 1
//= size 7

//# level 3 `Record<string, T>` is a mutable string-key dictionary
const d: Record<string, number> = {};
d["a"] = 1;
d.b = 2;
console.log(d.a, d["b"]);
//= 1 2

//# level 3 `Readonly` of a dictionary without named properties is the same dictionary
const d: Record<string, number> = { a: 1 };
const view: Readonly<Record<string, number>> = d;
d.a = 2;
console.log(view === d, view.a);
//= true 2

//# level 4 An assertion cannot invent a required dictionary member
interface Counts { size: number; [key: string]: number; }
function counts(d: Record<string, number>): Counts { return d as Counts; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# level 4 An assertion cannot widen the writable dictionary value type
function wide(d: Record<string, number>): Record<string, number | string> { return d as Record<string, number | string>; }
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Record<string, number>' and the destination is 'Record<string, string | number>'. Expose a readonly view or copy the fields.

//# level 4 A predicate must prove a required named dictionary member
interface Counts { size: number; [key: string]: number; }
function isCounts(d: Record<string, number>): d is Counts { return Object.hasOwn(d, "size"); }
const d: Record<string, number> = { size: 1 };
if (isCounts(d)) console.log(d.size + 1);
//! Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.

//# level 4 A named readonly member of a dictionary can be read
interface Counts { readonly size: number; [key: string]: number; }
const d: Counts = { size: 1 };
console.log(d.size);
//= 1

//# level 4 A method declared beside a string index needs a receiver
interface Calls { [key: string]: () => number; size(): number; }
function use(d: Calls): void { console.log(d.size()); }
use({ size: () => 2 });
//! = Caldril cannot yet compile a method on another kind of value. Call the method directly on a receiver with a declared type.

//# level 4 A numeric index can read a numeric key
function use(d: { [key: number]: string }): void { console.log(d[1] ?? "-"); }
use({ 1: "a" });
//= a

//# level 3 A missing key traps, as an index outside an array does
const d: Record<string, number> = {};
console.log(d.a);
//^ trap TypeMismatch: main.ts:2:13: KeyPresent

//# A fixed object is read through a dictionary type
// spec: CMP-HIL-006(12)
const shape = { x: 1 }; const dictionary: { [key: string]: number } = shape;
console.log("x" in dictionary ? dictionary["x"] : "none", "y" in dictionary ? dictionary["y"] : "none", Object.keys(dictionary).join());
//= 1 none x

//# and it is not written through that type
const shape = { x: 1 }; const dictionary: { [key: string]: number } = shape;
dictionary["y"] = 2;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is '{ [key: string]: number; }'. Write through the original type or make a separate copy.

//# A fixed object is read through a Record
// spec: CMP-HIL-006(12)
const shape = { x: 1 }; const dictionary: Record<string, number> = shape;
console.log("x" in dictionary ? dictionary["x"] : "none", "y" in dictionary ? dictionary["y"] : "none", Object.keys(dictionary).join());
//= 1 none x

//# and it is not written through that type
const shape = { x: 1 }; const dictionary: Record<string, number> = shape;
dictionary["y"] = 2;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ x: number; }' and the destination is 'Record<string, number>'. Write through the original type or make a separate copy.

//# A missing key gives undefined when the type argument includes it.
function read<T>(d: Record<string, T>, k: string): T { return d[k]; }
console.log(read<string | undefined>({}, "a"));
//= undefined

//# unless the read tests for absence; declare `Record<string, T | undefined>` to read it as absent
function missing<T>(d: Record<string, T>, k: string): boolean { return d[k] === undefined; }
function read<T>(d: Record<string, T | undefined>, k: string): T | undefined { return d[k]; }
console.log(missing<number>({}, "a"), read<number>({}, "a") === undefined);
//= true true

//# level 4 A read through an index signature must handle a missing key
const o = { a: 1 };
const d: { [key: string]: number } = o;
console.log(d["a"]);
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 3 test the key first with `Object.hasOwn(dictionary, key)`, or declare the value type as `T | undefined`
const d: Record<string, number> = {};
const e: Record<string, number | undefined> = {};
const value = e.a;
console.log(Object.hasOwn(d, "a") ? d.a : "none", value === undefined ? "none" : value);
//= none none

//# `Object.fromEntries` builds a fresh dictionary from any iterable of fixed string-key pairs, a Map and its `entries()` included.
const pairs: [string, number][] = [["a", 1]];
const map = new Map<string, number>([["a", 1]]);
function* each(): Generator<[string, number]> { yield ["a", 1]; }
console.log(Object.fromEntries(pairs).a, Object.fromEntries(map).a, Object.fromEntries(map.entries()).a, Object.fromEntries(each()).a);
//= 1 1 1 1

//# delete is refused on a dictionary type that also names required keys, since a key chosen at run time may be one of them
interface Mixed { [key: string]: number; size: number } function f(d: Mixed, k: string) { delete d[k]; }
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.

//# Object.hasOwn distinguishes an omitted optional field from explicit undefined.
interface Row { x?: number } function f(row: Row) { return Object.hasOwn(row, 'x'); }
console.log(f({}), f({ x: undefined }));
//= false true

//# level 4 Object.hasOwn tests the original row
const row = [{ x: 1 }][0]!;
console.log(Object.hasOwn(row, "x"));
//= true

//# object.keys, Object.values and Object.entries of anything but a dictionary
/** @library a */ export interface A { readonly [key: string]: number; }
function f(a: A) { return Object.keys(a); }
//! native-conversion

//# level 2 Refused for deleting a property with `delete` — library and values, delete removes a dictionary key
const d: Record<string, number> = { a: 1, b: 2, "c-d": 3 };
console.log(delete d["a"], delete d["missing"], delete (d).b, Object.keys(d).join(","));
d["a"] = 4;
const key = "c-d";
delete d[key];
console.log(Object.hasOwn(d, key), Object.hasOwn(d, "a"), Object.entries(d).length, d["a"]);
interface Held { [key: string]: { n: number } }
const held: Held = { x: { n: 1 }, y: { n: 2 } };
const alias = held;
for (const k of Object.keys(held)) delete alias[k];
console.log(Object.keys(held).length);
function drop<T>(from: Record<string, T>, k: string): Record<string, T> { delete from[k]; return from; }
console.log(Object.values(drop({ p: "q", r: "s" }, "p")).join(","));
function table(): Record<string, number> { console.log("table"); return d; }
const gone = delete table()[await Promise.resolve("a")];
console.log(gone, Object.hasOwn(d, "a"));
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# library and values, object has own tells a stored absent value from a missing key
const d: Record<string, number | undefined> = { a: 1, gone: undefined };
console.log(Object.hasOwn(d, "a"), Object.hasOwn(d, "gone"), Object.hasOwn(d, "b"));
console.log(Object.hasOwn(d, "toString"), Object.hasOwn(d, "__proto__"), Object.hasOwn(d, ""));
d["b"] = undefined;
console.log(Object.hasOwn(d, "a"), Object.hasOwn(d, "b"), globalThis.Object["hasOwn"](d, "gone"));
console.log(Object.hasOwn({ x: 1 } as Record<string, number>, "x"));
//= true true false
//= false false false
//= true true true
//= true

//# level 3 library and values, object values snapshots in insertion order
const counts: Record<string, number> = { "10": 1, "2": 2, last: 2 };
let calls = 0;
function source(): Record<string, number> { calls++; return counts; }
counts["10"] = 3;
const before = Object.values(source());
const copy = Object.values(counts);
counts["2"] = 4;
counts.more = 5;
before[0] = 9;
console.log(calls, before.join(","), copy.join(","), Object.values(counts).join(","));
console.log(Object.values<number>({}).length, Object.values({ a: 7 }).join(","));
//= 1 9,3,2 2,3,2 4,3,2,5
//= 0 7

//# level 3 The dictionary is built at the value type its destination asks for
const map = new Map<string, number>([["a", 1]]);
const d: Record<string, number | string> = Object.fromEntries(map);
d.b = "x";
console.log(d.a, d.b);
//= 1 x

//# including inside a `JsonValue` and at the one dictionary member of a union that can hold the values (the dictionary of `JsonValue | Node`)
class Node { constructor(readonly name: string) {} }
const map = new Map<string, number>([["a", 1]]);
const value: JsonValue = { inner: Object.fromEntries(map) };
const either: JsonValue | Node = Object.fromEntries(map);
console.log(JSON.stringify(value));
console.log(either instanceof Node ? "node" : JSON.stringify(either));
//= {"inner":{"a":1}}
//= {"a":1}

//# level 2 Refused for deleting a property with `delete` — A read after a `delete` is still checked: where its type says the value is present and the read does not test for absence, an absent one traps.
const d: Record<string, number> = { a: 1 };
delete d.a;
console.log(d.a);
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# `delete` is refused on a dictionary type that also names required keys
interface Counts { size: number; [key: string]: number; }
function remove(d: Counts, key: string): void { delete d[key]; }
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.

//# Closed shapes that something else can hold do not have `Object.hasOwn`
const part: { a: number; b?: number } = { a: 1 }; const other: { a: number; b?: number; c?: number } = part; other.c = 1;
console.log(Object.hasOwn(part, "b"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; b?: number | undefined; }' and the destination is '{ a: number; b?: number | undefined; c?: number | undefined; }' at 'c'. Write through the original type or make a separate copy.

//# level 2 Refused for declaring getters or setters in object literals — `in` and `Object.hasOwn` ask a `const` that holds an object literal, and that nothing else holds, for any text
const COLORS = { red: 1, "dark-blue": 2 } as const; const isColor = (k: string): k is keyof typeof COLORS => Object.hasOwn(COLORS, k);
for (const k of ["red", "dark-blue", "zz", "toString"]) console.log(k, k in COLORS, Object.hasOwn(COLORS, k), isColor(k) ? COLORS[k] : 0);
const o: { a: number; b?: string } = { a: 1 }, names = ["a", "b", "c"]; const show = () => console.log(names.map(n => n in o), names.map(n => Object.hasOwn(o, n)));
show(); o.b = "x"; show(); console.log("c" in o);
const commands = { start() { return "s"; }, stop: () => "t", get size() { return 2; } };
for (const k of ["start", "stop", "size", "go"]) console.log(k in commands, Object.hasOwn(commands, k));
let n = 0; const next = () => (n++, "red"); console.log(next() in COLORS, Object.hasOwn(COLORS, next()), n);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 3 The prototype still supplies a name while an optional own member is absent
const o: { a: number; toString?: () => string; other?: number } = { a: 1 };
function show(k: string) { console.log(k in o, Object.hasOwn(o, k)); }
show("toString"); show("other");
o.toString = () => "own"; show("toString");
function make(): { a: number; constructor?: Function } { console.log("make"); return { a: 1 }; }
console.log("constructor" in make());
//= true false
//= false false
//= true true
//= make
//= true

//# An unrelated key with the same spelling gives away neither a local nor a private field
const codes = { ok: 1 };
const other = { codes: 3 };
class Table {
    private readonly codes = { ok: 2 };
    has(k: string) { return k in this.codes; }
}
console.log(other["codes"], Object.hasOwn(codes, "ok"), new Table().has("ok"));
//= 3 true true

//# level 3 the object can be returned when every test is made
const count = (strand: string) => {
  const found = { A: 0, C: 0 };
  strand.split("").forEach(c => { if (!(c in found)) throw new Error("no " + c); if (c === "A") found.A++; else found.C++; });
  return found;
};
console.log(count("ACA")); try { count("AX"); } catch (e) { console.log((e as Error).message); }
//= { A: 2, C: 1 }
//= no X

//# level 4 A retained function cannot write through a wider dictionary
const fs: ((k: string) => boolean)[] = []; const make = () => { const o = { a: 1 }; fs.push(k => k in o); return o; };
const p: { a: number; z?: number } = make(); p.z = 1; console.log(fs[0]!("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# level 4 A retained reduce seed cannot write through a wider dictionary
let has = (k: string) => false;
function make() {
    const o = { a: 1 };
    has = [1].reduce((f, n) => f, (k: string) => k in o);
    return o;
}
const p: { a: number; z?: number } = make(); p.z = 1; console.log(has("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A callback can save itself for a later write
let has = (k: string) => false;
function make() {
    const o = { a: 1 };
    ["a"].map(function check(k: string): boolean { has = check; return k in o; });
    return o;
}
const p: { a: number; z?: number } = make(); p.z = 1; console.log(has("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A suspended callback can observe a write after return
function make() {
    const o = { a: 1 };
    [1].map(async () => { await Promise.resolve(1); const k: string = "z"; return k in o; });
    return o;
}
const p: { a: number; z?: number } = make(); p.z = 1;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A method can expose its receiver
const o = { a: 1, grow() { const p: { a: number; z?: number } = this; p.z = 1; } }; o.grow(); const k: string = "z"; console.log(k in o);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; grow(): void; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 3 a private readonly field that holds an object literal, and an enum, are asked in the same way
class Reg { static readonly #codes = { a: 1, b: 2 }; readonly #m = { x: 1, y: { z: 1 } } as const; private static readonly names = { q: 1 }; has(k: string) { return k in this.#m; } static code(k: string) { return Object.hasOwn(Reg.#codes, k) ? Reg.#codes[k as "a" | "b"] : -1; } static named = (k: string) => k in Reg.names; } console.log(new Reg().has("x"), new Reg().has("z"), Reg.code("b"), Reg.code("c"), Reg.named("q"), Reg.named("w"));
enum Color { Red = "r", Blue = "b" } const is = (s: string): s is keyof typeof Color => s in Color; console.log(is("Red"), is("r"), Object.hasOwn(Color, "Blue"), Object.hasOwn(Color, "toString"), "toString" in Color); enum N { A, B, C = 7, D = -1 } const j = (s: string) => s in N; console.log(j("A"), j("0"), j("7"), j("2"), j("-1"), j("D")); const k: string = "Red"; if (is(k)) console.log(Color[k]);
//= true false 2 -1 true false
//= true false true false true
//= true true true false true true
//= r

//# level 4 A computed namespace access can expose a mutable record
namespace N { export const T = { a: 1 }; export const has = (k: string) => k in T; } const p: { a: number; z?: number } = N["T"]; p.z = 1; console.log(N.has("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A shorthand member can retain the original object
const o = { a: 1 }; const holder: { o: { a: number; z?: number } } = { o }; holder.o.z = 1; const k: string = "z"; console.log(k in o);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A pattern can expose a shared field
class R { private readonly map = { a: 1 }; has(k: string) { return k in this.map; } give() { const { map } = this; const p: { a: number; z?: number } = map; p.z = 1; } } const r = new R(); r.give(); console.log(r.has("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A computed key can expose a private field to a wider view
class Table {
    private readonly map = { a: 1 };
    has(k: string) { return Object.hasOwn(this.map, k); }
    grow() { const key = "map"; const p: { a: number; z?: number } = this[key]; p.z = 1; }
}
const t = new Table(); t.grow(); console.log(t.has("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A quoted field can escape through dot access
class Table {
    private readonly "map" = { a: 1 };
    has(k: string) { return k in this.map; }
    grow() { const p: { a: number; z?: number } = this.map; p.z = 1; }
}
const t = new Table(); t.grow(); console.log(t.has("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 4 A computed binding can expose a private field to a wider view
class Table {
    private readonly map = { a: 1 };
    has(k: string) { return k in this.map; }
    grow() { const key = "map"; const { [key]: item } = this; const p: { a: number; z?: number } = item; p.z = 1; }
}
const t = new Table(); t.grow(); console.log(t.has("z"));
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ a: number; }' and the destination is '{ a: number; z?: number | undefined; }' at 'z'. Write through the original type or make a separate copy.

//# level 2 Refused for replacing a method at run time — `in` asks a dictionary for an entry by any text
const d: Record<string, number> = { a: 1 }; for (const k of ["a", "b", "toString"]) console.log(k in d);
d["toString"] = 4; delete d.a; console.log("a" in d, "toString" in d);
const count = (words: string[]) => { const c: Record<string, number> = {}; for (const w of words) { if (!(w in c)) c[w] = 0; c[w]++; } return c; }; console.log(count(["x", "y", "x"]));
const f = (m: Record<string, number> | undefined, k: string) => m && k in m ? m[k] : -1; console.log(f(undefined, "a"), f({ a: 3 }, "a"), f({ a: 3 }, "b"));
//! Replacing a method at run time is not in Caldril at level 2. Pass the replacement as a callback.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# `Record<K, V>` over a finite union of string or number literals, including enum members, is a fixed shape.
enum Side { Left, Right }
enum Name { A = "a", B = "b" }
const strings: Record<"x" | "y", number> = { x: 1, y: 2 };
const numbers: Record<1 | 2, number> = { 1: 3, 2: 4 };
const sides: Record<Side, number> = { [Side.Left]: 5, [Side.Right]: 0 };
const names: Record<Name, number> = { [Name.A]: 0, [Name.B]: 6 };
console.log(strings.x, strings["y"], numbers[1], numbers[2], sides[Side.Left], names[Name.B]);
//= 1 2 3 4 5 6

//# `record[key]` reads or writes its declared property
const d: Record<"x" | "y", number> = { x: 1, y: 2 };
function set(key: "x" | "y", value: number): number { d[key] = value; return d[key]; }
console.log(set("y", 5), d.y);
//= 5 5

//# level 4 A write through a wider alias must preserve the original field type
const d: Record<"x", number> = { x: 1 };
const wide: Record<"x", number | string> = d;
wide.x = "bad"; console.log(d.x + 1);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Record<"x", number>' and the destination is 'Record<"x", string | number>' at 'x'. Write through the original type or make a separate copy.

//# alone A key outside that set at runtime traps.
enum Side { One = 1, Two = 2 }
const sides: Record<Side, number> = { [Side.One]: 1, [Side.Two]: 2 };
const key: number = 3;
console.log(sides[key as Side]);
//^ trap TypeMismatch: main.ts:4:13: expected Number

//# level 4 array indices precede ordinary keys even after assignment
const d: Record<string, number> = { b: 1, "2": 2, a: 3, "1": 4 };
d["0"] = 5;
d["2"] = 6;
d.b = 7;
console.log(Object.keys(d).join(), JSON.stringify(d));
//= 0,1,2,b,a {"0":5,"1":4,"2":6,"b":7,"a":3}

//# level 2 Refused for deleting a property with `delete` — legacy dictionary deletion and reinsertion (delete is refused at every HIL level)
const d: Record<string, number> = { b: 1, "2": 2, a: 3, "1": 4 };
d["0"] = 5;
delete d["2"];
d["2"] = 6;
d.b = 7;
console.log(Object.keys(d).join(), JSON.stringify(d));
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 3 a dictionary has only the keys that were added
const d: Record<string, number> = {};
console.log(d.toString === undefined, d["constructor"] === undefined, d["__proto__"] === undefined);
d["__proto__"] = 3;
console.log(d["__proto__"], Object.keys(d).join());
//= true true true
//= 3 __proto__

//# a readonly dictionary type with another value type is refused
const d: Record<string, number> = { a: 1 };
const r: Readonly<Record<string, number | string>> = d;
console.log(r.a);
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 3 the spread of a dictionary in a dictionary literal copies its entries
const a: Record<string, number> = { a: 1, b: 2 };
const b: Record<string, number> = { b: 3, c: 4 };
const both: Record<string, number> = { ...a, ...b, a: 9 };
console.log(both, a, { id: 0, ...a } as Record<string, number>);
const wider: Record<string, number | string | null> = { s: "x", ...a };
const held: Readonly<Record<string, number>> = a;
const mine: Record<string, number> = { ...held };
mine["z"] = 5;
console.log(wider, mine, held);
const some = (o?: Record<string, number>, on = true): Record<string, number> => ({ ...o, ...(on ? { a: 1 } : {}), ...(on && o) });
console.log(some(), some({ b: 2 }), some({ a: 5 }, false));
enum E { A = "a", B = "b" }
const named: Record<E, number> = { [E.A]: 1, [E.B]: 2 };
const numbered: Record<1 | 2, string> = { 1: "a", 2: "b" };
const part: Partial<Record<"x" | "y", number>> = { x: 1 };
console.log({ ...named, c: 3 } as Record<string, number>, { ...numbered, x: "c" } as Record<string, string>, { ...part, z: 2 } as Record<string, number>);
const items: Record<string, { a: number }> = { x: { a: 1 } };
const seen: Record<string, { readonly a: number | null }> = { ...items };
console.log(seen["x"]!.a, seen["x"] === items["x"]);
//= { a: 9, b: 3, c: 4 } { a: 1, b: 2 } { id: 0, a: 1, b: 2 }
//= { s: "x", a: 1, b: 2 } { a: 1, b: 2, z: 5 } { a: 1, b: 2 }
//= { a: 1 } { b: 2, a: 1 } { a: 5 }
//= { a: 1, b: 2, c: 3 } { "1": "a", "2": "b", x: "c" } { x: 1, z: 2 }
//= 1 true

//# level 3 grouping, counting and indexing with a spread of what is gathered so far
const countBy = <T, K extends string>(xs: readonly T[], key: (x: T) => K): Record<string, number> =>
    xs.reduce<Record<string, number>>((acc, x) => ({ ...acc, [key(x)]: (acc[key(x)] ?? 0) + 1 }), {});
const groupBy = <T>(xs: readonly T[], key: (x: T) => string): Record<string, T[]> =>
    xs.reduce<Record<string, T[]>>((acc, x) => ({ ...acc, [key(x)]: [...(acc[key(x)] ?? []), x] }), {});
const keyBy = <T extends { id: string }>(xs: readonly T[]): Record<string, T> =>
    xs.reduce((acc, x) => ({ ...acc, [x.id]: x }), {} as Record<string, T>);
const words = ["b", "a", "b"];
console.log(countBy(words, w => w), groupBy([1, 2, 3], x => x % 2 === 1 ? "odd" : "even"), keyBy([{ id: "p", v: 1 }, { id: "q", v: 2 }]));
const merge = <T>(a: Record<string, T>, b: Record<string, T>) => ({ ...a, ...b });
console.log(merge({ a: 1 }, { b: 2 })["b"], ["a", "b"].map((k, i) => ({ [k]: i + 1 })).reduce((a, x) => ({ ...a, ...x })));
//= { b: 2, a: 1 } { odd: [1, 3], even: [2] } { p: { id: "p", v: 1 }, q: { id: "q", v: 2 } }
//= 2 { a: 1, b: 2 }

//# level 3 a state object with a dictionary that each step copies
interface Item { readonly id: string; readonly n: number }
interface State { readonly byId: Readonly<Record<string, Item>>; readonly ids: readonly string[] }
const add = (state: State, item: Item): State => ({ ...state, byId: { ...state.byId, [item.id]: item }, ids: [...state.ids, item.id] });
const one = add({ byId: {}, ids: [] }, { id: "a", n: 1 });
const two = add(one, { id: "b", n: 2 });
console.log(two, Object.keys(one.byId).length, two.byId["a"] === one.byId["a"]);
//= { byId: { a: { id: "a", n: 1 }, b: { id: "b", n: 2 } }, ids: ["a", "b"] } 1 true

//# level 3 a literal with a spread dictionary or a computed key is a dictionary where nothing declares its type
const d: Record<string, number> = { a: 1 };
let copy = { ...d };
copy["z"] = 3;
copy = { ...copy, ["k" + String(copy["z"])]: 4 };
const fresh = { p: 1, ["k" + String(1)]: 2 };
console.log(copy, d, fresh, { by: { ...d } });
const other: Record<string, number> = copy;
other["y"] = 5;
console.log(Object.keys(copy).length, JSON.stringify({ ...d, q: 2, ["r" + String(1)]: 3 }));
const unknown: unknown = { ...d };
console.log(JSON.stringify(unknown), Object.entries({ ...d, ...copy }).length);
const maybe: Partial<Record<string, number>> = { ...d, b: undefined };
console.log(maybe, Object.keys({ ...maybe }).length);
//= { a: 1, z: 3, k3: 4 } { a: 1 } { p: 1, k1: 2 } { by: { a: 1 } }
//= 4 {"a":1,"q":2,"r1":3}
//= {"a":1} 4
//= { a: 1, b: undefined } 2

//# a JSON object takes the entries of a dictionary
type Json = null | string | number | boolean | Json[] | { [key: string]: Json };
interface JsonObject { [key: string]: Json }
const a: JsonObject = { x: 1, y: [2] };
const counts: Record<string, number> = { n: 1 };
const all: JsonObject = { ...a, ...counts, z: null };
console.log(JSON.stringify(all), JSON.stringify(a));
//= {"x":1,"y":[2],"n":1,"z":null} {"x":1,"y":[2]}

//# level 4 A dictionary spread must fit the destination index type
const d: Record<string, string> = { a: "x" };
const r: Record<string, number> = { ...d, b: 1 };
//! Writing a dictionary entry that may have an incompatible type is not in Caldril at level 4. Use a value that fits every possible key or write the named entry last.

//# level 4 A dictionary spread with matching entry types preserves each key
const d: Record<string, string> = { a: "x" };
const r: Record<string, string> = { ...d, b: "y" };
console.log(r.a ?? "-", r.b ?? "-");
//= x y

//# a spread before the entry of a key with a type of its own
interface Sized { readonly [key: string]: number | string; readonly size: number }
const d: Record<string, string> = { size: "no", a: "b" };
const sized: Sized = { ...d, size: 4 };
const more: Sized = { ...sized, c: "d" };
console.log(sized, more.size);
//= { size: 4, a: "b" } 4

//# what a variable holds keeps its value type
const d: Record<string, number | string> = { a: 1 };
const copy = { ...d };
const wider: Record<string, number | string | null> = copy;
wider["b"] = null;
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '{ [x: string]: string | number; }' and the destination is 'Record<string, string | number | null>'. Write through the original type or make a separate copy.

//# level 4 A spread copies a dictionary alongside a named property
const d: Record<string, number> = { a: 1 };
const o = { ...d, b: 2 };
console.log(o.b);
//= 2

//# level 4 An accessor in a dictionary literal is refused
const d: Record<string, number> = { get size() { return 1; } };
console.log(d.size);
//! Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method.
//! A lookup that assumes the key exists is not in Caldril at level 4. Check key in object before reading object[key], or handle undefined at the read.

//# level 2 Refused for deleting a property with `delete` — an optional named property of a dictionary is undefined where the key is missing
interface Env { [key: string]: string | undefined; PATH?: string; HOME?: string }
const env: Env = { USER: "u", PATH: "/bin" };
console.log(env.PATH, env.HOME, env.USER, env["NONE"], "HOME" in env);
env.HOME = "/root"; env["10"] = "ten"; env["9"] = "nine";
const { HOME = "none", SHELL = "sh" } = env;
console.log(HOME, SHELL, Object.keys(env).join());
delete env.PATH; delete env["USER"];
console.log(env.PATH, Object.entries(env).map(([k, v]) => `${k}=${v}`).join());
const open: Record<string, string | undefined> = env; open.PATH = "again"; console.log(env.PATH);
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 3 a dictionary with a readonly index signature is read
interface Prices { readonly [name: string]: number; tea: number }
const written: Record<string, number> = { tea: 2 };
const total = (p: { readonly [name: string]: number }): number => Object.values(p).reduce((a, b) => a + b, 0);
const prices: Prices = { cake: 3, tea: 2 };
const view: { readonly [name: string]: number } = written; written.pie = 5;
console.log(prices.tea, prices["cake"], total(prices), total(written), view["pie"], Object.keys(prices).join());
//= 2 3 5 7 5 cake,tea

//# level 3 a missing key of a readonly dictionary traps
const view: { readonly [name: string]: number; tea: number } = { tea: 1 };
console.log(view["none"].toFixed());
//^ trap TypeMismatch: main.ts:2:13: KeyPresent

//# a dictionary with a readonly index signature is not written, and does not become one that is
interface Prices { readonly [name: string]: number; tea: number }
function raise(p: Prices): void { p.tea = 3; }
function open(p: Prices): Record<string, number> { return p; }
function widen(p: Readonly<Record<string, number>>): Record<string, number> { return p; }
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Prices' and the destination is 'Record<string, number>'. Write through the original type or make a separate copy.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Readonly<Record<string, number>>' and the destination is 'Record<string, number>'. Write through the original type or make a separate copy.

//# level 3 the strings of a pattern are the keys of a dictionary
type Ids = { [key: `id-${string}`]: number };
type Row = { [key: `data-${string}`]: number; name: string; note?: string };
const n = 7, ids: Ids = { "id-b": 2, "id-a": 1 };
ids[`id-${n}`] = 7; ids["id-a"]++;
console.log(ids["id-a"], ids[`id-${n}`], Object.keys(ids).join());
const row: Row = { name: "x", "data-a": 1 };
row["data-b"] = 2; row.name += "!";
console.log(row.name.length, row.note, row["data-b"] + 1, Object.keys(row).join());
const record: Record<`id-${string}`, number> = ids; console.log(record["id-b"]);
//= 2 7 id-b,id-a,id-7
//= 2 undefined 3 name,data-a,data-b
//= 2

//# level 3 a missing key of a pattern traps
const ids: { [key: `id-${string}`]: number } = { "id-a": 1 };
console.log(ids["id-none"].toFixed());
//^ trap TypeMismatch: main.ts:2:13: KeyPresent

//# a dictionary with more than one index signature gives each key the type of its own
type Both = { [key: `n-${string}`]: number; [key: `s-${string}`]: string };
type Read = { readonly [key: string]: string | number; readonly [key: `n-${string}`]: number };
const both: Both = { "s-a": "one", "n-a": 1 };
both["n-b"] = both["n-a"] + 1; both["s-b"] = both["s-a"].toUpperCase();
console.log(both["n-b"], both["s-b"], Object.keys(both).join());
const read: Read = { x: "y", "n-x": 4 };
console.log(read["n-x"] * 2, typeof read["x"], Object.keys(read).join());
//= 2 ONE s-a,n-a,n-b,s-b
//= 8 string x,n-x

//# level 4 A dynamic write must respect the narrower named entry
type Patterns = { [key: `a${string}`]: number; [key: `${string}b`]: string };
type Mixed = { readonly [key: string]: number; [key: `n-${string}`]: number };
interface Named { [key: string]: number | string; size: number }
function use(a: Patterns, b: Mixed, c: Named): void {}
function corrupt(d: Named, k: string): void { d[k] = "bad"; console.log(d.size + 1); }
corrupt({ size: 1 }, "size");
//! Writing by a key that can select the protected member 'size' is not in Caldril at level 4. Use a known writable key and a value allowed by that member, or store the dictionary separately.

//# a dictionary that is only read has named properties of a narrower type
class Dog { constructor(public name: string) {} }
interface Item { readonly [key: string]: unknown; id: number; tags: string[]; dog?: Dog; pos: { x: number } }
interface Kinds { readonly [key: string]: string | number | undefined; kind: "a" | "b"; size?: number }
const item: Item = { other: "o", id: 2, tags: ["x"], pos: { x: 4 } };
console.log(item.id + 1, item.tags.length, item.dog?.name, item.pos.x, item["other"], Object.keys(item).join());
const { id, dog = new Dog("rex") } = item; console.log(id * 2, dog.name);
const kinds: Kinds = { kind: "b", more: 1 };
console.log(kinds.kind === "b", kinds.size, kinds.more);
const wide: Readonly<Record<string, unknown>> = item; console.log(wide["id"]);
//= 3 1 undefined 4 o other,id,tags,pos
//= 4 rex
//= true undefined 1
//= 2

//# level 4 A dictionary cannot acquire a stronger entry promise through assignment
interface Sized { readonly [key: string]: number | string | undefined; size?: number }
function claim(d: Record<string, number | string | undefined>): Sized { return d; }
function open(d: Sized): Record<string, number | string | undefined> { return d; }
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Record<string, string | number | undefined>' and the destination is 'Sized' at 'size'. Use a readonly view with stable member types.
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Sized' and the destination is 'Record<string, string | number | undefined>'. Write through the original type or make a separate copy.

//# level 4 A named dictionary entry keeps its own array type
interface Lists { readonly [key: string]: (number | string)[]; counts: number[] }
function use(d: Lists): void { console.log(d.counts.join()); }
use({ counts: [1, 2] });
//= 1,2

//# level 4 A readonly use can inspect an array through a dynamic key
interface Lists { readonly [key: string]: (number | string)[]; counts: number[] }
function use(d: Lists, key: string): void { console.log(d[key]?.join()); }
use({ counts: [1, 2] }, "counts");
//= 1,2

//# level 4 A dynamic key cannot write a wider item to a named array
interface Lists { readonly [key: string]: (number | string)[]; counts: number[] }
function use(d: Lists): void {}
function corrupt(d: Lists, k: string): void { d[k]?.push("bad"); console.log(d.counts.join()); }
corrupt({ counts: [1] }, "counts");
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]' at 'counts'. Write through the original type or make a separate copy.

//# level 4 A saved dictionary entry cannot widen its named array type
interface Lists { readonly [key: string]: (number | string)[]; counts: number[] }
function use(d: Lists, key: string): void { const other = d[key]; other?.push("bad"); console.log(d.counts.join()); }
use({ counts: [1, 2] }, "counts");
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]' at 'counts'. Write through the original type or make a separate copy.

//# level 3 the spread of an object in a dictionary literal adds its members as entries
interface Point { x: number; y?: number }
const point: Point = { x: 1 }, full: Point = { x: 1, y: 2 };
const make = (p: Point, more: boolean, last?: { z: number }): Record<string, number> => ({ a: 0, y: 9, ...p, ...{ b: 3 }, ...(more && { m: 5 }), ...last, end: 6 });
console.log(JSON.stringify(make(point, false)));
console.log(JSON.stringify(make(full, true, { z: 7 })));
class Pair { left = 1; right = "r"; private hidden = 0; }
const pair: Record<string, unknown> = { ...new Pair() }; console.log(pair.left, pair.right);
//= {"a":0,"y":9,"x":1,"b":3,"end":6}
//= {"a":0,"y":2,"x":1,"b":3,"m":5,"z":7,"end":6}
//= 1 r

//# the spread of an object in a JSON object adds its members, and leaves out one that holds undefined
interface Data { a: number; b?: string; c: string | undefined; n: string | null; rest: JsonValue }
const json = (d: Data): JsonObject => ({ first: 0, ...d, last: null });
const rows: JsonObject = { rows: [{ id: "a", n: 1 }].map(r => ({ ...r })) }; console.log(JSON.stringify(rows));
console.log(JSON.stringify(json({ a: 1, c: undefined, n: null, rest: [1] })));
console.log(JSON.stringify(json({ a: 1, b: "b", c: "c", n: "n", rest: {} })));
//= {"rows":[{"id":"a","n":1}]}
//= {"first":0,"a":1,"n":null,"rest":[1],"last":null}
//= {"first":0,"a":1,"b":"b","c":"c","n":"n","rest":{},"last":null}

//# level 3 a spread member that holds undefined is an entry, and one that is missing is none
const part: { a?: number } = { a: 1 }; const taken: { a?: number | undefined } = { a: undefined };
const made: Record<string, number> = { ...part }; console.log(made.a);
const wide: Record<string, number | undefined> = { ...taken }; console.log(Object.keys(wide).join(), wide.a);
//= 1
//= a undefined

//# level 3 a spread member that holds undefined traps where the dictionary's value type does not include it, also where it is replaced
const part: { a?: number | undefined; b: number } = { a: undefined, b: 1 };
const made: Record<string, number> = { ...part, a: 4 };
//^ trap TypeMismatch: main.ts:2:38: expected Number

//# level 4 Spreading a type parameter requires known keys
function generic<T extends { a: number }>(t: T): Record<string, unknown> { return { ...t }; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 A computed property must fit a named entry it can overwrite
interface Sized { readonly [key: string]: number | string; size: number }
const make = (key: string): Sized => ({ size: 1, [key]: "x" });
//! Writing a dictionary entry that may have an incompatible type is not in Caldril at level 4. Use a value that fits every possible key or write the named entry last.

//# level 4 A final named property replaces any colliding computed key
interface Sized { readonly [key: string]: number | string; size: number }
const make = (key: string): Sized => ({ [key]: "x", size: 1 });
console.log(make("size").size + 1);
//= 2

//# level 2 Refused for writing or deleting a field through an incompatible type — a test with `in` asks a dictionary for the key that its type names
interface Sizes { [key: string]: number | undefined; size?: number }
interface Exact { [key: string]: number; size: number }
const none: Sizes = {}, one: Sizes = { size: undefined }, exact: Exact = { size: 1 }, table: Record<string, number> = exact;
console.log("size" in none, "size" in one, "size" in exact); delete table["size"]; console.log("size" in exact);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 2. The source type is 'Exact' and the destination is 'Record<string, number>'. Write through the original type or make a separate copy.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 4 Enumeration cannot assume a closed set of fields or use unchecked entry values
// spec: CMP-HIL-006(1,9)
interface Point { x: number; y: number }
const written: Point = { y: 2, x: 1 };
const inOrder: Point = { x: 1, y: 2 };
for (const p of [written, inOrder]) console.log(Object.keys(p).join(), Object.values(p).join(), Object.entries(p).map(([k, v]) => k + "=" + v).join());
const mixed = { name: "a", size: 3 };
const values: (string | number)[] = Object.values(mixed);
for (const v of values) console.log(typeof v === "number" ? v + 1 : v.toUpperCase());
for (const [k, v] of Object.entries(mixed)) console.log(k, v);
function report(row: { name: string; size: number }): string { return Object.entries(row).map(([k, v]) => `${k}: ${v}`).join("; "); }
console.log(report({ size: 1, name: "n" }), report(mixed));
console.log(Object.keys({}).length, Object.keys({ b: 1, a: 2 }).join());
const keyed = { "a b": 1, $: 2, __x: 3 };
console.log(Object.keys(keyed).join("|"), JSON.stringify(Object.keys(inOrder)));
let made = 0;
function make(): Point { made++; return { y: 5, x: 4 }; }
console.log(Object.values(make()).join(), made);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Arithmetic on an unchecked `any` is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 List the entries in insertion order after checking the value
// spec: CMP-HIL-006(1,9)
interface Point { x: number; y: number }
const written: Point = { y: 2, x: 1 };
const inOrder: Point = { x: 1, y: 2 };
for (const p of [written, inOrder]) console.log(Object.keys(p).join(), Object.values(p).join(), Object.entries(p).map(([k, v]) => k + "=" + String(v)).join());
const mixed = { name: "a", size: 3 };
const values: (string | number)[] = Object.values(mixed);
for (const v of values) console.log(typeof v === "number" ? v + 1 : v.toUpperCase());
for (const [k, v] of Object.entries(mixed)) console.log(k, v);
function report(row: { name: string; size: number }): string { return Object.entries(row).map(([k, v]) => `${k}: ${v}`).join("; "); }
console.log(report({ size: 1, name: "n" }), report(mixed));
console.log(Object.keys({}).length, Object.keys({ b: 1, a: 2 }).join());
const keyed = { "a b": 1, $: 2, __x: 3 };
console.log(Object.keys(keyed).join("|"), JSON.stringify(Object.keys(inOrder)));
let made = 0;
function make(): Point { made++; return { y: 5, x: 4 }; }
console.log(Object.values(make()).join(), made);
//= y,x 2,1 y=2,x=1
//= x,y 1,2 x=1,y=2
//= A
//= 4
//= name a
//= size 3
//= size: 1; name: n name: a; size: 3
//= 0 b,a
//= a b|$|__x ["x","y"]
//= 5,4 1

//# level 3 an optional member is listed where the object has it, also when it is undefined
interface Options { a?: number; b?: string | undefined; c: number }
function show(o: Options): void { console.log(Object.keys(o).join(), Object.values(o).length, Object.entries(o).map(([k, v]) => k + ":" + String(v)).join(" ")); }
show({ c: 1 });
show({ c: 1, a: 2 });
show({ b: undefined, c: 1 });
show({ a: 1, b: "b", c: 3 });
const late: Options = { c: 1 };
late.b = "late"; show(late);
late.a = 7; show(late);
late.b = "again"; show(late);
late.c = 9; show(late);
const other: Options = { b: "x", c: 1 };
other.a = 1; show(other);
//= c 1 c:1
//= c,a 2 c:1 a:2
//= b,c 2 b:undefined c:1
//= a,b,c 3 a:1 b:b c:3
//= c,b 2 c:1 b:late
//= c,b,a 3 c:1 b:late a:7
//= c,b,a 3 c:1 b:again a:7
//= c,b,a 3 c:9 b:again a:7
//= b,c,a 3 b:x c:1 a:1

//# level 3 spreads, rests and JSON.stringify agree with Object.keys on the members and their order
interface Options { a?: number; b?: number; c?: number }
function show(o: Options): void { console.log(Object.keys(o).join() + ";" + Object.values(o).join()); }
const ca: Options = { c: 3, a: 1 };
const b: Options = { b: 2 };
show({ ...ca, ...b });
show({ ...b, ...ca });
show({ b: 0, ...ca, ...b });
show({ ...ca, a: 9, b: 8 });
show({ a: 9, ...ca });
show({ ...{}, ...ca });
const none: Options | undefined = [ca, undefined][1];
show({ ...none, ...b, ...ca });
const { a, ...rest } = ca as { a?: number; b?: number; c?: number };
show(rest);
const late: Options = {}; late.c = 1; late.b = 2; late.a = 3;
show(late); show({ ...late }); 
const { c, ...left } = late; show(left);
const copy: Options = { ...ca }; copy.b = 5; show(copy);
const twice = { ...{ y: 1, x: 2 }, z: 3, x: 4 };
console.log(Object.keys(twice).join(), JSON.stringify({ y: 1, x: 2, z: 3 }), Object.keys({ y: 1, x: 2, z: 3 }).join());
//= c,a,b;3,1,2
//= b,c,a;2,3,1
//= b,c,a;2,3,1
//= c,a,b;3,9,8
//= a,c;1,3
//= c,a;3,1
//= b,c,a;2,3,1
//= c;3
//= c,b,a;1,2,3
//= c,b,a;1,2,3
//= b,a;2,3
//= c,a,b;3,1,5
//= y,x,z {"y":1,"x":2,"z":3} y,x,z

//# level 3 the fields of a class, a base's first, without its accessors, statics and private members
class Base { id = 1; protected hidden = 2; #secret = 3; get secret(): number { return this.#secret + this.hidden; } static made = 0; }
class Item extends Base { name = "n"; constructor(readonly size: number) { super(); } }
const item = new Item(4);
console.log(Object.keys(item).filter((k) => k !== "hidden").sort().join());
interface Named { name: string; id: number }
const seen: Named = item;
console.log(seen.name, item.secret);
class Pair<T> { constructor(public first: T, public second: T) {} }
console.log(Object.keys(new Pair("a", "b")).join(), Object.values(new Pair(1, 2)).join());
//= id,name,size
//= n 5
//= first,second 1,2

//# level 2 Refused for deleting a property with `delete` — delete d?.[key] removes the key where there is a dictionary
type Counts = Record<string, number>;
function key(): string { console.log("key"); return "a"; }
function drop(d: Counts | undefined): boolean { return delete d?.[key()]; }
const d: Counts = { a: 1, b: 2 };
console.log(drop(d), Object.keys(d).join());
console.log(drop(undefined));
interface Held { counts?: Counts }
const held: Held = { counts: d };
const lacks: Held = {};
delete held.counts?.b; delete lacks.counts?.b; delete lacks?.counts?.["b"];
console.log(Object.keys(d).length);
function nul(d: Counts | null): boolean { return delete d?.x; }
console.log(nul(null), nul(d));
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 3 generic code, copies through a wider type, classes and handlers
function pair<T>(b: T, a: T): string { const o = { b, a }; return Object.keys(o).join() + Object.values(o).length; }
console.log(pair(1, 2), pair("x", "y"));
interface Boxed<T> { value: T; note?: string }
function keys<T>(box: Boxed<T>): string { return Object.entries(box).map(([k]) => k).join(); }
const box: Boxed<number> = { note: "n", value: 1 };
console.log(keys(box), keys({ value: "s" }));
interface A { a: number }
interface D { a: number; readonly d?: number }
const y = { d: 2, a: 1 }, seen: A = y;
console.log(Object.keys({ ...y, a: 1 }).join());
const dup = { ...{ a: 1 }, ...{ b: 1, a: 2 }, c: 3 };
console.log(Object.keys(dup).join(), Object.values(dup).join());
class P { constructor(readonly z: number, public y: number) {} w = 3; }
console.log(Object.keys(new P(1, 2)).sort().join());
class Q { private n = 1; a?: string = "s"; b = this.n; }
console.log(Object.keys(new Q()).filter((k) => k !== "n").join());
async function later(o: { q: number; r?: string }): Promise<string> { let s = ""; for (const k of Object.keys(o)) { await Promise.resolve(); s += k; } return s; }
console.log(await later({ r: "", q: 1 }), await later({ q: 1 }));
type Both = { m: number } & { n?: string };
const both: Both = { n: "x", m: 1 };
console.log(Object.keys(both).join());
const held: { k: string } = { k: "" };
for (held.k of Object.keys(both)) { }
console.log(held.k);
const nested = { a: { d: 1, c: 2 }, l: [1, 2] };
for (const k of Object.keys(nested.a)) console.log(k);
let total = 0;
for (const v of Object.values({ q: 1, r: 2 })) total += v;
console.log(total, "keys" in { keys: 1 }, Object.keys({ s: 1 }).length);
const o2: { a?: number; b?: number; c?: number } = { a: 1, c: 3 };
o2.b = 2; const o3 = { ...o2 }; o3.a = 5; const { b: _b, ...o4 } = o3;
console.log(Object.keys(o2).join(), Object.keys(o3).join(), Object.keys(o4).join());
let step: { x?: number; y: number } = { y: 1 };
for (let i = 0; i < 2; i++) step = { ...step, x: i };
console.log(Object.entries(step).map((e) => e.join("=")).join());
const maybe = [o2, undefined][1];
console.log(Object.keys({ z: 1, ...maybe }).join(), Object.keys({ ...(total > 1 ? { t: 1 } : { t: 2 }), s: 1 }).join());
//= b,a2 b,a2
//= note,value value
//= d,a
//= a,b,c 2,1,3
//= w,y,z
//= a,b
//= rq q
//= n,m
//= m
//= d
//= c
//= 3 true 1
//= a,c,b a,c,b a,c
//= y=1,x=1
//= z t,s

//# a dictionary with named entries is listed as a dictionary
interface Counts { size: number; [key: string]: number }
const c: Counts = { b: 1, size: 2 }; c.a = 3;
console.log(Object.keys(c).join(), Object.values(c).join());
for (const k of Object.keys(c)) console.log(k);
//= b,size,a 1,2,3
//= b
//= size
//= a

//# level 4 Object.keys and spread need all fields and the class view must declare the optional field
// spec: CMP-HIL-006(1,12)
interface Point { x: number; readonly y?: number }
const wide = { z: "text", y: 2, x: 1 };
const point: Point = wide;
console.log(Object.keys(point).join(), Object.values(point).join(), Object.keys(wide).join());
for (const k of Object.keys(point)) console.log(k);
const copy = { ...point };
console.log(Object.keys(copy).join());
function first(p: { x: number }): string { return Object.keys(p).join(); }
console.log(first(wide));
class Both { b = 1; x = 2; m = "m"; }
const both: Point = new Both();
console.log(Object.entries(both).map(([k, v]) => k + String(v)).join());
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Both' and the destination is 'Point'. Declare the optional member in the source type.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 List and copy all own fields through the checked point view
// spec: CMP-HIL-006(1,12)
interface Point { x: number; readonly y?: number }
const wide = { z: "text", y: 2, x: 1 };
const point: Point = wide;
console.log(Object.keys(point).join(), Object.values(point).join(), Object.keys(wide).join());
for (const k of Object.keys(point)) console.log(k);
const copy = { ...point };
console.log(Object.keys(copy).join());
function first(p: { x: number }): string { return Object.keys(p).join(); }
console.log(first(wide));
class Both { declare readonly y?: number; b = 1; x = 2; m = "m"; }
const both: Point = new Both();
console.log(Object.entries(both).map(([k, v]) => k + String(v)).join());
//= z,y,x text,2,1 z,y,x
//= z
//= y
//= x
//= z,y,x
//= z,y,x
//= b1,x2,mm

//# Error has no enumerable own keys.
interface Said { message: string; name: string }
const said: Said = new Error("no");
console.log(Object.keys(said).length);
//= 0

//# level 3 Object.keys of a copy of an error seen as a plain object
interface Said { message: string; name: string }
const said: Said = new Error("no");
const copy = { ...said }; console.log(copy.message.length);
console.log(Object.keys(copy).join());
//^ trap TypeMismatch: main.ts:3:14: KeyPresent for message

//# level 4 Object.keys returns the array indices
console.log(Object.keys([1]).join());
//= 0

//# level 4 Object.values needs the enumerable own keys of a map
Object.values(new Map<string, number>());
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 Object.entries needs the enumerable own keys of a set
Object.entries(new Set<string>());
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 Object.values requires known keys across a union
function f(o: { a: number } | { b: string }): number { return Object.values(o).length; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# Object.keys of a union of objects gives the names that the types which the object is give its members, in the object's order
function f(o: { a: number; c?: string } | { b: string }): string[] { return Object.keys(o); }
const late: { a: number; c?: string } = { c: "x", a: 1 };
console.log(f({ a: 1 }), f({ b: "" }), f(late), f({ a: 1, c: undefined }));
//= ["a"] ["b"] ["c", "a"] ["a", "c"]

//# Object.keys of an object that can be absent is refused
function f(o: { a: number } | undefined): string[] { return Object.keys(o); }
//! TS2769

//# level 4 Object.keys on an instance lists its data and leaves out prototype methods
class A { a = 1; m(): void {} }
console.log(Object.keys(new A()).join());
//= a

//# Object.keys of a type parameter's value gives the names of the type that it is given
function f<T extends { a: number }>(o: T): string[] { return Object.keys(o); }
console.log(f({ a: 1 }).join(), f({ b: 2, a: 1 }).join());
//= a b,a

//# level 3 Object.values and Object.entries of a type parameter's value give the members of the type that it is given
interface A { a: number }
function f<T extends A>(o: T): number { return Object.values(o).length + Object.entries(o).length; }
console.log(f({ a: 1 }), f({ b: "x", a: 1 }));
//= 2 4

//# level 4 A type parameter does not prove the keys for Object.values or Object.entries
function f<T extends { a: number }>(o: T): number { return Object.values(o).length + Object.entries(o).length; }
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 Object.keys includes own enumerable fields of an error
class E extends Error { a = 1; }
console.log(Object.keys(new E()).join());
//= a

//# level 4 Object.keys enumerates own properties through the object type
function f(o: object): string[] { return Object.keys(o); }
console.log(f({ x: 1 }).join());
//= x

//# Object.values of an object with declared members takes no type arguments
interface A { a: number } interface B extends A { b?: string } function f(o: B): number[] { return Object.values<A>(o); }
//! TS2322
//! TS2345

//# level 4 Object.keys cannot enumerate an open class constructor
class A { static a = 1; } Object.keys(A);
//! = Caldril cannot yet compile the keys of an open value. Declare the required fields explicitly and check a discriminating property before using a narrower type.

//# level 4 Object.keys cannot enumerate an open function
function g(): void {} Object.keys(g);
//! = Caldril cannot yet compile the keys of an open value. Declare the required fields explicitly and check a discriminating property before using a narrower type.

//# level 4 A stored Object.keys remains callable
const f = Object.keys; console.log(f({ a: 1 }).length);
//= 1

//# delete d?.[key] is refused on a dictionary with named entries
interface Counts { size: number; [key: string]: number }
function f(d: Counts | undefined, k: string): void { delete d?.[k]; }
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.

//# delete o?.a is refused on an object with declared members
function f(d: { a?: number } | undefined): void { delete d?.a; }
//! Deleting a property with `delete` is not in Caldril at level 4. Use a Map with delete or assign undefined to an optional slot.

//# level 3 an object of another project says its order
import { make, show, type Options } from "L/a.ts";
const o = make(); console.log(Object.keys(o).join()); o.a = 1; console.log(Object.keys(o).join());
show({ c: 1, a: 2 }); const m: Options = { c: 3 }; m.b = 1; m.a = 4; show(m); show({ ...o, c: 9 });
//@ L/a.ts
export interface Options { a?: number; b?: number; c: number }
export function make(): Options { return { c: 1, b: 2 }; }
export function show(o: Options): void { console.log(Object.keys(o).join()); for (const k of Object.keys(o)) console.log(k); }
//= c,b
//= c,b,a
//= c,a
//= c
//= a
//= c,b,a
//= c
//= b
//= a
//= c,b,a
//= c
//= b
//= a

//# an object of another project that lists no members itself says its order
import { make } from "L/a.ts";
const o = make(); o.a = 1; console.log(Object.keys(o).join());
//@ L/a.ts
export interface Options { a?: number; b?: number; c: number }
export function make(): Options { return { c: 1, b: 2 }; }
//= c,b,a

//# an instance of another project seen through its interface
import { A, type V } from "L/a.ts";
const v: V = new A(); console.log(Object.keys(v).join());
//@ L/a.ts
export interface V { x: number; y: number }
export class A implements V { y = 1; x = 2; }
//= y,x

//# Object.keys of a linked class uses field order
import { A } from "L/a.ts";
console.log(Object.keys(new A()).join());
//@ L/a.ts
export class A { y = 1; x = 2; }
//= y,x

//# level 4 Object.keys of a module lists its exports
import * as ns from "./a.ts"; console.log(Object.keys(ns).length);
//@ a.ts
export const a = 1;
//= 1

//# level 3 nested members, empty, unions of values, readonly, in functions generic over nothing
interface Row { readonly id: number; tags: string[]; at?: { x: number } | null }
const row: Row = { tags: ["t"], id: 1, at: null };
for (const [k, v] of Object.entries(row)) console.log(k, v === null ? "null" : Array.isArray(v) ? v.join() : typeof v);
const fns = { inc: (n: number) => n + 1, dbl: (n: number) => n * 2 };
console.log(Object.values(fns).map((f) => f(4)).join(), Object.keys(fns).join());
const flags: Record<"p" | "q", boolean> = { q: true, p: false };
console.log(Object.entries(flags).map(([k, v]) => k + String(v)).join());
//= tags t
//= id number
//= at null
//= 5,8 inc,dbl
//= qtrue,pfalse

//# level 3 Object.values of a member that can be undefined has undefined in its type
const s: { x?: number; y: number } = { y: 1, x: undefined };
console.log(Object.entries(s).map((e) => String(e[1])).join());
const wider: (number | string | undefined)[] = Object.values(s); wider.push("q"); console.log(wider.length);
const n: number[] = Object.values({ a: 1 }); n.push(2); console.log(n.join());
console.log(Object.values({}).length);
//= 1,undefined
//= 3
//= 1,2
//= 0

//# level 4 Object.values must account for an optional member
const s: { x?: number; y: number } = { y: 1 }; const v: number[] = Object.values(s); console.log(v.length);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 An explicit type argument cannot drop undefined from Object.values
const s: { x?: number; y: number } = { y: 1 }; const v = Object.values<number>(s); console.log(v.length);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 a finite record is an object with declared members, and Object.values gives them
const row: Record<'x' | 'y', number> = { y: 2, x: 1 };
interface Row { x: number } function values(row: Row) { return Object.values(row); }
console.log(Object.values(row).join(), values({ x: 1 }).join());
//= 2,1 1

//# level 4 Enumeration through a narrower view cannot hide a class accessor as data
// spec: CMP-HIL-006(1,3)
class Base { protected hidden = 1; id = 2; get twice(): number { return this.hidden * 2; } static made = 0; }
class Item extends Base { private secret = 3; #own = 4; name = "n"; get sum(): number { return this.secret + this.#own; } }
const item = new Item();
console.log(Object.keys(item).join(), Object.values(item).join(), item.twice, item.sum);
for (const k of Object.keys(item)) console.log(k);
const seen: { name: string; readonly twice: number } = item;
console.log(Object.keys(seen).join(), seen.twice);
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.
//! Exposing a class accessor as a data property is not in Caldril at level 4. The source type is 'Item' and the destination is '{ name: string; readonly twice: number; }' at 'twice'. Declare the accessor in the exposed type.

//# level 3 Enumerate public, private and protected own fields while excluding accessors and hash names
// spec: CMP-HIL-006(1,3)
class Base { protected hidden = 1; id = 2; get twice(): number { return this.hidden * 2; } static made = 0; }
class Item extends Base { private secret = 3; #own = 4; name = "n"; get sum(): number { return this.secret + this.#own; } }
const item = new Item();
console.log(Object.keys(item).join(), Object.values(item).join(), item.twice, item.sum);
for (const k of Object.keys(item)) console.log(k);
const seen: { name: string; get twice(): number } = item;
console.log(Object.keys(seen).join(), seen.twice);
//= hidden,id,secret,name 1,2,3,n 2 7
//= hidden
//= id
//= secret
//= name
//= hidden,id,secret,name 2

//# level 3 the spread of an object in a dictionary adds the members in the order in which the object got them
interface P { y: number; x: number; w?: number }
const p: P = { x: 1, y: 2 };
const f: Record<string, number> = { ...p };
console.log(JSON.stringify(f));
p.w = 3;
const g: Record<string, number> = { w: 0, ...p };
console.log(JSON.stringify(g));
const j: JsonObject = { ...p, z: 1 }; console.log(JSON.stringify(j));
function opt(q?: P): Record<string, number> { return { a: 1, ...q }; }
console.log(JSON.stringify(opt(p)), JSON.stringify(opt()));
//= {"x":1,"y":2}
//= {"w":3,"x":1,"y":2}
//= {"x":1,"y":2,"w":3,"z":1}
//= {"a":1,"x":1,"y":2,"w":3} {"a":1}

//# level 3 an object rest of a copy of an error does not say its order
interface Said { message: string; name: string }
const said: Said = new Error("no");
const { code, ...rest } = { ...said, code: 1 };
console.log(Object.keys(rest).join());
//^ trap TypeMismatch: main.ts:3:15: KeyPresent for message

//# level 3 a copy of an error does not have its message, which is not enumerable
interface Said { message: string; name: string }
const said: Said = new Error("no"), one: { message: string } = said;
console.log(one.message, Object.keys(one).length);
const copy = { ...said };
console.log(copy.message);
//^ trap TypeMismatch: main.ts:4:14: KeyPresent for message

//# level 3 array indices come first after spread, rest and a later assignment
interface N { 1: string; 2: string; b?: number }
const o: N = { 2: "two", 1: "one" };
console.log(Object.keys(o).join(), Object.keys({ ...o, b: 1 }).join());
o.b = 3;
const { 2: two, ...rest } = o;
console.log(two, Object.keys(rest).join(), Object.keys({ b: 0, ...o }).join());
//= 1,2 1,2,b
//= two 1,b 1,2,b

//# level 3 the spread of an error in a dictionary, which shows an order that the error does not say, stops
interface Said { message: string; name: string }
const said: Said = new Error("no"), one: { message: string } = said;
const single: Record<string, string> = { ...one }; console.log(single.message);
const both: Record<string, string> = { ...said }; console.log(both.message);
//^ trap TypeMismatch: main.ts:3:64: KeyPresent

//# level 3 alone The pairs of a dictionary or a Map may have a type parameter as their type
function toMap<P extends readonly [string, unknown]>(ps: readonly P[]): Map<string, unknown> { return new Map(ps); }
function size<P extends [string, number]>(ps: Iterable<P>): number { return new Map(ps).size; }
function toRecord<P extends readonly [string, number]>(ps: P[]) { return Object.fromEntries(ps); }
function each<P extends readonly [string, number]>(ps: Iterable<P>) { return Object.fromEntries(ps); }
const xs: [string, number][] = [["a", 1], ["a", 2]];
console.log(toMap(xs).get("a"), toMap([["q", "z"]]).get("q"), size(xs), toRecord(xs)["a"], each(new Set([["k", 5] as const]))["k"]);
//= 2 z 1 2 5

//# level 2 Refused for deleting a property with `delete` — an entry is deleted by its name after a dot from a value whose type is an index signature
function mk() { const o: { [k: string]: number } = { a: 1, b: 2 }; return o; }
const v = mk(); delete v.b; console.log(Object.keys(v).join());
interface D { [k: string]: number } const d: D = { x: 1, y: 2 }; delete d.x; console.log(Object.keys(d).join());
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# level 3 a spread into a dictionary leaves out the members with a private name
class V { a = 1; #p = "x"; b = 2; } class W extends V { c = 3; #p = 4; } class O { #p = 1; }
const s: Record<string, number> = { z: 0, ...new W() }; const t: Record<string, unknown> = { ...new V() }; const o: Record<string, number> = { ...new O() };
console.log(JSON.stringify(s), Object.keys(t).join(), Object.keys(o).length);
//= {"z":0,"a":1,"b":2,"c":3} a,b 0

//# level 2 Refused for declaring getters or setters in object literals — a spread of a literal with accessors into a dictionary calls its getters once
let n = 0;
const s: Record<string, number> = { x: 0, ...{ b: 2, get a() { n++; return this.b + 1; }, set a(v: number) { }, c: 3 }, y: 9 };
const t: { [k: string]: unknown } = { ...{ ...{ get a() { return 1; } }, b: 2 }, b: 3 };
console.log(JSON.stringify(s), s.a, n, t.a, t.b);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 3 a spread of an instance of a generic class into a dictionary
class V<T> { a: T; e?: T; b = 2; #p = "x"; constructor(a: T) { this.a = a; } get c(): T { return this.a; } }
const v = new V(7); const s: Record<string, number | undefined> = { ...new V<number>(1), q: 1 }; const t: Record<string, number | undefined> = { q: 1, ...v };
const f = <T extends number>(x: T): Record<string, number | undefined> => ({ ...new V<T>(x) });
console.log(s.a, s.b, t.q, t.a, f(3).a, Object.keys(s).sort().join());
//= 1 2 1 7 3 a,b,e,q

//# level 3 the rest of a pattern that names every member, and an empty literal, have no names
const { a, ...none } = { a: 1 }; const o = {}; const f = ({ b, ...left }: { b: number }): number => Object.keys(left).length;
for (const k of Object.keys(none)) console.log(k); for (const k of Object.keys(o)) console.log(k);
const s: Record<string, number> = { ...none, q: 1 };
console.log(a, Object.keys(none).length, Object.keys(o).length, f({ b: 1 }), Object.keys(s).join());
//= 1 0 0 0 q

//# level 4 Object.keys preserves keys through the empty object type
const o: {} = { z: 1 }; console.log(Object.keys(o).join());
//= z

//# level 2 Refused for declaring getters or setters in object literals — lists that start empty, spreads into dictionaries and rests without members, joined
class V<T> { #p = 1; constructor(public a: T) { } }
const l = []; l.push((n: number): Record<string, number> => ({ ...new V<number>(n) })); l.push((n: number): Record<string, number> => ({ ...{ get b() { return n; } } }));
for (const f of l) console.log(JSON.stringify(f(2)));
const d = []; d.push({ a: 1 }); d.push({ b: "t" }); for (const x of d) if (x.a !== undefined) { const s: Record<string, number> = { ...{ get c() { return x.a; } } }; console.log(s.c); } else console.log(x.b);
const { 1: x, ...none } = { 1: "a" } as Record<1, string>; console.log(x, Object.keys(none).length);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# level 3 Object.entries and Object.values of a dictionary give a new array whose place has a wider type
type JsonValue = string | number | boolean | null | JsonValue[] | { [key: string]: JsonValue };
const text = (value: JsonValue): string => JSON.stringify(value);
const counts: Record<string, number> = { a: 1 };
const wider: Record<string, number | null> = Object.fromEntries(Object.entries(counts));
wider.a = null;
const values: (number | string)[] = Object.values(counts);
values.push("x");
const seen = new Map<string, number | string>(Object.entries(counts)), kinds = new Set<number | string>(Object.values(counts));
console.log(counts.a, wider.a, values.join(), seen.size, kinds.has(1), text(Object.fromEntries(Object.entries(counts))));
//= 1 null 1,x 1 true {"a":1}

//# level 4 Object.values must preserve the element type of a shared array
const lists: Record<string, number[]> = { a: [1] };
const wider: (number | string)[][] = Object.values(lists);
console.log(wider.length);
//! Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'number[][]' and the destination is '(string | number)[][]' at '[]'. Expose a readonly view or copy the fields.

//# level 3 a dictionary type with a written key signature may join a type parameter with another type
type D<T> = { [key: string]: T | number };
function get<T>(d: { [key: string]: T | number }): T | number { return d["a"]!; }
function put<T>(d: D<T>, v: T): void { d["b"] = v; d["n"] = 4; }
function make<T>(v: T): { [key: string]: T | undefined } { return { a: v, u: undefined }; }
class C<T> { d: { [key: string]: T | number } = {}; add(v: T): D<T> { this.d["a"] = v; this.d["b"] = 1; return this.d; } }
function deep<T>(o: { [key: string]: { v: T | number } }): T | number { return o["a"]!.v; }
const d: { [key: string]: string | number } = { a: "x" };
put(d, "y");
const m: Record<string, string | undefined> = make("m"), c = new C<string>().add("q");
console.log(get<string>(d), d["b"], d["n"], m["a"], m["u"], c["a"], c["b"], deep<string>({ a: { v: "z" } }));
//= x y 4 m undefined q 1 z

//# level 2 Refused for deleting a property with `delete` — A key that is known only as the program runs is asked of a dictionary with `in`
function has(r: Readonly<Record<string, number>>, k: string): boolean { return k in r; }
const counts: Record<string, number> = { a: 0 }; const keys = ["a", "b"]; for (const k of keys) { if (!(k in counts)) counts[k] = 9; }
console.log(has(counts, "a"), has(counts, "z"), counts["b"], keys.filter((k) => k in counts).length);
const o: Record<string, number> | undefined = keys.length > 1 ? counts : undefined; if (o && keys[1]! in o) { delete o["b"]; console.log(keys[1]! in o); }
const seen: string[] = []; const key = (k: string) => { seen.push("key"); return k; }; const table = () => { seen.push("table"); return counts; };
console.log(key("a") in table(), seen.join());
const things: { [name: string]: unknown } = { x: undefined }; console.log(keys[0]! in things, "x".trim() in things);
//! Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.

//# a key of a type parameter reads and writes a Record over known keys
type M = Record<"a" | "b", number>;
function get<K extends keyof M>(m: M, k: K): M[K] { return m[k]; }
function put<K extends keyof M>(m: M, k: K, v: M[K]): void { m[k] = v; }
const m: M = { a: 1, b: 2 }; put(m, "b", 3); console.log(get(m, "a"), get(m, "b"));
enum E { A = "a", B = "b" }
const lists: Record<E, string[]> = { [E.A]: [], [E.B]: [] };
const add = <K extends E>(k: K, s: string): number => { lists[k].push(s); return lists[k].length; };
console.log(add(E.B, "x"), lists);
const run: Record<"inc" | "dbl", (n: number) => number> = { inc: n => n + 1, dbl: n => n * 2 };
class Op<K extends "inc" | "dbl"> { constructor(readonly k: K) {} of(n: number): number { return run[this.k](n); } }
console.log(new Op("inc").of(1), new Op("dbl").of(5));
//= 1 3
//= 1 { a: [], b: ["x"] }
//= 2 10

//# level 3 alone a spread of a dictionary beside an object rest, a class, library functions, promises and arrays at a wider type
const d: Record<string, number> = { a: 1, b: 2 };
const { a, ...rest } = d;
const e = { ...rest, c: 3 } as Record<string, number>;
for (const k of Object.keys({ ...rest, ...e })) console.log(k);
class P { x = 1; y = 2; }
const mixed: Record<string, number> = { ...rest, ...new P() };
console.log(a, e, mixed);
let evolving; evolving = { ...d }; evolving["z"] = 3;
console.log(evolving, d);
const by: Record<string, (x: number) => number> = { abs: Math.abs };
const more: Record<string, (x: number) => number> = { ...by, neg: x => -x };
console.log(Object.keys(more).map(k => more[k]!(-2)).join(), more["abs"] === by["abs"]);
const made: Record<string, Promise<number>> = { a: Promise.resolve(1) };
const wide: Record<string, Promise<number | string>> = { ...made, b: Promise.resolve("x") };
console.log(await wide["a"], await wide["b"]);
const lists: Record<string, number[]> = { a: [1] };
const views: Record<string, readonly (number | string)[]> = { ...lists };
console.log(views, views["a"]!.length);
//= b
//= c
//= 1 { b: 2, c: 3 } { b: 2, x: 1, y: 2 }
//= { a: 1, b: 2, z: 3 } { a: 1, b: 2 }
//= 2,2 true
//= 1 x
//= { a: [1] } 1

//# level 3 alone a spread of a dictionary in a tagged union, in a union with a string and through an indexed read
type Event = { kind: "a"; tags: Record<string, string> } | { kind: "b"; n: number };
const next = (e: Event): Event => e.kind === "a" ? { ...e, tags: { ...e.tags, seen: "yes" } } : { ...e, n: e.n + 1 };
console.log(next({ kind: "a", tags: { x: "1" } }), next({ kind: "b", n: 1 }));
type D = string | Record<string, number>;
const f = (d: D): D => typeof d === "string" ? d : { ...d, z: 1 };
console.log(f("s"), f({ a: 1 }));
const o = { b: { ...({ n: 1 } as Record<string, number>) }, t: 1 };
const read = <K extends keyof typeof o>(k: K): (typeof o)[K] => o[k];
console.log(read("b"), read("t"));
//= { kind: "a", tags: { x: "1", seen: "yes" } } { kind: "b", n: 2 }
//= s { a: 1, z: 1 }
//= { n: 1 } 1

//# alone a dictionary of another project is spread, and one that a library made by a spread
import { merge, type Table, base, own } from "Lib/lib.ts";
const t: Table = { ...base, y: 2 };
const o = { ...own }; o["k"] = 9;
console.log(merge(t, { z: 3 }), t, o, own);
//@ Lib/lib.ts
export interface Table { [k: string]: number }
export const base: Table = { x: 1 };
export const own = { ...base };
export const merge = (a: Table, b: Table): Table => ({ ...a, ...b });
//= { x: 1, y: 2, z: 3 } { x: 1, y: 2 } { x: 1, k: 9 } { x: 1 }

//# level 4 Reject the unmentioned optional field and for-in over the view
// spec: CMP-HIL-006(1,12)
interface Point { x: number; readonly y?: number }
class Both { b = 1; x = 2; get half(): number { return 1; } }
const points: Point[] = [{ x: 1 }, new Both()], wide = { z: "t", x: 3, y: 1 }; points.push(wide);
for (const point of points) console.log(Object.keys(point).join());
for (const k in points[1]!) console.log(k);
function either(v: { a: number } | { x: number }): string { return Object.keys(v).join(); }
console.log(either(wide), either({ a: 1 }));
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Both' and the destination is 'Point'. Declare the optional member in the source type.
//! A `for...in` loop is not in Caldril at level 4. Iterate over Object.keys with for of.

//# level 3 List the visible own fields with Object.keys through both views
// spec: CMP-HIL-006(1,12)
interface Point { x: number; readonly y?: number }
class Both { declare readonly y?: number; b = 1; x = 2; get half(): number { return 1; } }
const points: Point[] = [{ x: 1 }, new Both()], wide = { z: "t", x: 3, y: 1 }; points.push(wide);
for (const point of points) console.log(Object.keys(point).join());
for (const k of Object.keys(points[1]!)) console.log(k);
function either(v: { a: number } | { x: number }): string { return Object.keys(v).join(); }
console.log(either(wide), either({ a: 1 }));
//= x
//= b,x
//= z,x,y
//= b
//= x
//= z,x,y a

//# level 3 Object.values of an object that has more members than its type names stops the program
const wide = { z: "t", x: 3 }, seen: { x: number } = wide;
console.log(Object.values({ x: 1 }).join()); console.log(Object.values(seen).join());
//^ trap TypeMismatch: main.ts:2:58: expected Number

//# a dictionary spread over entries that have types of their own can replace them
type Problem = { title: string; status: number; detail?: string; readonly [k: string]: unknown };
function make(more: Record<string, unknown>): Problem { return { title: "t", status: 1, ...more }; }
console.log(make({ path: "p" }), make({ status: 2, detail: undefined }).status);
//! Writing a dictionary entry that may have an incompatible type is not in Caldril at level 4. Use a value that fits every possible key or write the named entry last.

//# a dictionary spread before the entry with a type of its own, which is written last
type Problem = { status: number; readonly [k: string]: unknown };
function make(more: Record<string, unknown>): Problem { return { ...more, status: 1 }; }
console.log(make({ status: "two", path: "p" }));
//= { status: 1, path: "p" }
