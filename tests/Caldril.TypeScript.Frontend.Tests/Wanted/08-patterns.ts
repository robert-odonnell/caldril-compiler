//# A readonly function member with a wider result
interface Source { readonly read: () => number | undefined }
function show(source: Source): string {
  return `${source.read() ?? "nothing"}`;
}
const sensor = { read: (): number => 21 };
console.log(show(sensor));
//= 21

//# A method called on [] itself
const none = [].slice();
const joined = [].concat([]);
console.log(none.length, joined.length);
//= 0 0

//# Spreading a route that has a method
type Route = { path: string; run(): string } | { path: string; redirect: string };
function withMethod(route: Route): string {
  const full = { ...route, method: "GET" };
  return `${full.method} ${full.path} ${"redirect" in full ? full.redirect : full.run()}`;
}
console.log(withMethod({ path: "/a", run: () => "ok" }), withMethod({ path: "/b", redirect: "/a" }));
//= GET /a ok GET /b /a

//# Adding a field to a Result<T>
type Result<T> = { value: T } | { error: string };
function timed<T>(result: Result<T>, ms: number): boolean {
  const entry = { ...result, ms };
  return "value" in entry && entry.ms > 1;
}
console.log(timed({ value: 3 }, 5), timed({ error: "no" }, 5));
//= true false

//# Defaults before the spread of a union
type Target = { host: string } | { path: string };
function complete(target: Target): string {
  const full = { host: "local", ...target };
  return "path" in full ? `${full.host}:${full.path}` : full.host;
}
console.log(complete({ host: "remote" }), complete({ path: "/tmp" }));
//= remote local:/tmp

//# Spreading a union that may be undefined
type Extra = { note: string } | { tag: number };
function row(id: number, extra?: Extra): string {
  const full = { id, ...extra };
  return Object.keys(full).join(",");
}
console.log(row(1), row(2, { tag: 5 }));
//= id id,tag

//# A literal's method with a wider parameter
interface Column { show: (value: number) => string }
const column: Column = {
  show(value: number | string): string { return `<${value}>`; },
};
console.log(column.show(4));
//= <4>

//# A generic function property for a generic method
interface Tools { wrap<T>(value: T): T[] }
const wrap = <T>(value: T): T[] => [value];
const made = { wrap };
const tools: Tools = made;
console.log(tools.wrap(3).length, tools.wrap("a").join(""));
//= 1 a

//# Single parameters for a rest of tuple type
interface Listener { call(...args: [string, number]): string }
const listener: Listener = {
  call(name, count) { return `${name} x${count}`; },
};
console.log(listener.call("tick", 3));
//= tick x3

//# A literal's function member with wider parameter
interface Column { title: string; format: (value: number) => string }
function show(value: number | string): string {
  return `<${value}>`;
}
const columns: Column[] = [{ title: "size", format: show }, { title: "count", format: show }];
console.log(columns.map((column) => column.title + column.format(3)).join(" "));
//= size<3> count<3>

//# level 3 A generic function as a literal's member
interface Options { pick: (items: string[]) => string }
function first<T>(items: T[]): T {
  return items[0];
}
const options: Options = { pick: first };
console.log(options.pick(["a", "b"]));
//= a

//# A Promise<number> in a wider promise member
interface Job { name: string; result: Promise<number | undefined> }
function load(): Promise<number> { return Promise.resolve(7); }
const loading = load();
const job: Job = { name: "size", result: loading };
console.log(job.name, await job.result);
//= size 7

//# Taking a method out of a number
const price = 3.14159;
const { toFixed } = price;
console.log(toFixed(2), toFixed(0));
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# Object.keys(...args)
const args: [Record<string, number>] = [{ a: 1, b: 2 }];
console.log(Object.keys(...args).join(" "));
//= a b

//# flat(...depth) with a tuple
const depth: [2] = [2];
const items = [[[1, 2], [3]], [[4]]];
console.log(items.flat(...depth).join(" "));
//= 1 2 3 4

//# A map callback that passes its arguments on
function numbered(name: string, index: number): string {
  return `${index + 1}. ${name}`;
}
const names = ["tea", "milk"];
const lines = names.map((...args: [string, number]) => numbered(...args).toUpperCase());
console.log(lines.join(" "));
//= 1. TEA 2. MILK

//# The empty tuple as a readonly array
function sum(values: readonly number[]): number {
  return values.reduce((total, value) => total + value, 0);
}
const none: [] = [];
console.log(sum(none), sum([1, 2]));
//= 0 3

//# A tuple type [string, ...T]
function tagged<T extends unknown[]>(tag: string, ...rest: T): [string, ...T] {
  return [tag, ...rest];
}
const [tag, count, open] = tagged("door", 2, true);
console.log(tag, count + 1, open);
//= door 3 true

//# A number[] asserted as a wider tuple
const parts: number[] = "3:4".split(":").map((part) => parseInt(part));
const pair = parts as [number, number | string];
console.log(pair[0] + 1, `${pair[1]}`);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# Taking map or concat out of an entry
const sizes = new Map<number, number>([[1, 2], [3, 4]]);
const seen: string[] = [];
for (const { map } of sizes) seen.push(map((n) => n * 10).join("-"));
console.log(seen.join(" "));
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# A rest in an object pattern over entries
const ages = new Map([["Ann", 41], ["Bo", 12]]);
const seen: string[] = [];
for (const { 0: name, ...rest } of ages) seen.push(`${name}${rest[1]}`);
console.log(seen.join(" "));
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 3 { ...item } of a type parameter T
function withId<T extends object>(item: T, id: number): T & { id: number } {
  return { ...item, id };
}
const user = withId({ name: "Ann" }, 7);
console.log(user.name, user.id);
//= Ann 7

//# Spreading a class with inherited static members
class Scale { static scale = 10; }
class Metric extends Scale { static unit = "m"; }
const settings = { ...Metric };
console.log(settings.unit, Object.keys(settings).join(" "));
//= m unit

//# Spreading one of two classes
class Small { static limit = 1; }
class Large { static limit = 100; }
function settings(large: boolean): number {
  const copy = { ...(large ? Large : Small) };
  return copy.limit;
}
console.log(settings(true), settings(false));
//= 100 1

//# const { max, ...others } = Math
const { max, ...others } = Math;
console.log(max(1, 2), others.min(1, 2));
//= 2 1

//# Taking max from Math in a loop's pattern
const seen: number[] = [];
for (const { max, min } of [Math]) seen.push(max(1, 2), min(1, 2));
console.log(seen.join(" "));
//= 2 1

//# Spreading a union whose members have different names
{
function f(x: { a: number } | { a: number; b: string }) { const r = { ...x }; return "b" in r ? r.a + r.b! : r.a + "-"; }
console.log(f({ a: 1 }), f({ a: 2, b: "q" }));
class K { z = 1; }
function which(x: { l: K } | { m: number[] }) { const r = { ...x, n: 1 }; return ("l" in r ? "l" + r.l!.z : "") + ("m" in r ? "m" + r.m!.length : "") + r.n; }
console.log(which({ l: new K() }), which({ m: [1, 2] }));
class A { v = 1; } class P extends A { p = 2; }
function copy(x: A | P) { const r = { ...x, z: 1 }; return `${r.v} ${"p" in r} ${r.z}`; }
console.log(copy(new A()), copy(new P()));
}
{
type Shape = { a: string; id: number } | { b: string; id: number };
function renumber(shape: Shape): Shape { return { ...shape, id: 9 }; }
const shape = renumber({ b: "b", id: 0 });
console.log(shape.id, "b" in shape ? shape.b : "none", "a" in shape);
}
{
type A = { a: number }; type B = { a: number; m: string };
const up = (y: A | B): A | B => ({ ...y, a: 5 }); const z = up({ a: 1, m: "x" }); console.log("m" in z ? z.m : "none");
const f = (k: number): { a: number; b: string } | { a: number } => k > 0 ? { a: 1, b: "x" } : { a: 2 };
const l = [{ ...f(1) }, { a: 12 }]; console.log("b" in l[0]!);
}
{
type Result<T> = { value: T } | { error: string };
function timed<T>(result: Result<T>, ms: number): boolean { const entry = { ...result, ms }; return "value" in entry && entry.ms > 1; }
console.log(timed({ value: 3 }, 5), timed({ error: "no" }, 5));
function get<T>(result: Result<T>, other: T): T { const e = { ...result, ms: 1 }; if ("value" in e) return e.value; return other; }
console.log(get({ value: 3 }, 5) + 1, get({ error: "no" }, 5), get({ value: { a: 1 } }, { a: 2 }).a);
}
{
type Target = { host?: string; port: number } | { path: string };
function complete(target: Target): void {
  const full = { host: "local", z: 1, ...target };
  console.log(full, "path" in full ? `${full.host}:${full.path}` : full.host + full.port, Object.keys(full));
}
complete({ port: 1 }); complete({ port: 2, host: "remote" }); complete({ path: "/tmp" });
}
{
type Extra = { note: string } | { tag: number };
function row(id: number, extra?: Extra): string {
  const full = { id, ...extra };
  return Object.keys(full).join(",") + ("note" in full) + ("tag" in full);
}
console.log(row(1), row(2, { tag: 5 }), row(3, { note: "n" }));
function text(extra: Extra | null): string { const full = { tag: 0, ...extra, end: true }; return "note" in full ? full.note + full.tag : "" + full.tag; }
console.log(text(null), text({ tag: 3 }), text({ note: "x" }));
}
//= 1- 2q
//= l11 m21
//= 1 false 1 1 true 1
//= 9 b false
//= x
//= true
//= true false
//= 4 5 1
//= { host: "local", z: 1, port: 1 } local1 ["host", "z", "port"]
//= { host: "remote", z: 1, port: 2 } remote2 ["host", "z", "port"]
//= { host: "local", z: 1, path: "/tmp" } local:/tmp ["host", "z", "path"]
//= idfalsefalse id,tagfalsetrue id,notetruefalse
//= 0 3 x0

//# An object rest over a union whose members leave different names
{
type U = { a: number; b: string } | { a: number; c: string };
function read(u: U): string {
  const { a, ...rest } = u;
  let text = `${a}`;
  if ("b" in rest) text += ` b=${rest.b}`;
  if ("c" in rest) text += ` c=${rest.c}`;
  return text;
}
const both = { a: 3, b: "p", c: "q" };
const asB: { a: number; b: string } = both, asC: { a: number; c: string } = both;
console.log(read({ a: 1, b: "x" }), read({ a: 2, c: "y" }));
console.log(read(asB), read(asC));
let k = 0, rest: { b: string } | { c: string };
const us: U[] = [{ a: 8, c: "z" }];
({ a: k, ...rest } = us[0]);
console.log(k, "c" in rest ? rest.c : rest.b);
}
{
class I { a = 1; constructor(public b: string) {} get c() { return 5; } }
class J<T> { a = 2; constructor(public d: T) {} }
function f(u: I | J<number> | { a: number; e?: string }): string | number {
    const { a, ...rest } = u;
    return "b" in rest ? rest.b : "d" in rest ? rest.d + 1 : rest.e ?? `none ${"e" in rest}`;
}
console.log(f(new I("b")), f(new J(4)), f({ a: 1 }), f({ a: 1, e: "e" }), f({ a: 1, e: undefined }));
}
{
type W = { a: number } | { a: number; s: string };
function g(u: W): string { const { a, ...rest } = u; return "s" in rest ? rest.s : `only ${a}`; }
console.log(g({ a: 1 }), g({ a: 1, s: "S" }));
}
{
type X = { a: number; b: string } | { a: number; c: string; d: number };
const v = { a: 1, b: "b", c: "c" };
const vb: { a: number; b: string } = v;
function h(u: X): string {
    const { a, ...rest } = u;
    if (!("b" in rest)) return rest.c;
    const all: { b: string; c?: string } = { ...rest };
    return `${all.b} ${all.c}`;
}
console.log(h(vb), h({ a: 1, b: "B" }), h({ a: 1, c: "C", d: 1 }));
}
{
interface A { id: number; a?: number; z: string }
interface B { id: number; b: string; c: number }
function show(v: A | B): void {
  const { id, ...rest } = v;
  if ("z" in rest) console.log(id, Object.keys(rest).join(), Object.keys({ ...rest }).join());
  else for (const k in rest) console.log(id, k);
}
const later: A = { id: 1, z: "z" };
later.a = 2;
show(later);
show({ a: 1, id: 3, z: "y" });
show({ c: 1, id: 2, b: "b" });
}
{
interface R { a?: number; b?: string; z?: number }
function f(v: { q: number; a: number } | { q: number; b: string }): R { const { q, ...r } = v; return { z: q, ...r }; }
const x = f({ q: 1, b: "x" }), y = f({ q: 2, a: 5 }); console.log(Object.keys(x).join(), x.b, Object.keys(y).join(), y.a);
}
{
const c = Math.max(1, 2) > 1; const u: { v: string; k: number } | null = c ? null : { v: "", k: 0 }; const { v, ...m } = u ?? { v: "f", j: 3 }; console.log(v, "j" in m); for (const { v, ...r } of [{ v: 1, k: 1 }, { v: 2, j: 3 }]) console.log(v, "k" in r);
}
{
const c = Math.max(1, 2) > 1; const u: { v: string; k: number } | null = c ? null : { v: "", k: 0 }; const { v, ...m } = u ?? { v: "f", j: 3 }; console.log(v, "j" in m, "k" in m); const n: { k: number } | { j: number } = m; console.log("j" in n);
}
{
const c = Math.max(1, 2) > 1; const u: { v: string; k: number } | null = c ? null : { v: "", k: 0 }; const { v, k = 7 } = u ?? { v: "f", k: 2, j: 3 }; console.log(v, k); let s = ""; const w: { v: string; k?: number } | undefined = c ? undefined : { v: "" }; const { v: y, k: z = 9 } = w ?? { v: "q" }; console.log(y, z); const { v: a, ...b } = u || { v: "g", j: 1 }; console.log(a, "k" in b);
}
//= 1 b=x 2 c=y
//= 3 b=p c=q 3 b=p c=q
//= 8 z
//= b 5 none false e none true
//= only 1 S
//= b c B undefined C
//= 1 z,a z,a
//= 3 a,z a,z
//= 2 c
//= 2 b
//= z,b x z,a 5
//= f true
//= 1 true
//= 2 false
//= f true false
//= true
//= f 2
//= q 9
//= g false
