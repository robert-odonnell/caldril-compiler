class Point { x = 1; go() {} toString() { return "point"; } }
interface Plain { a: number; b?: string }
interface Wide { a: number | string }
interface Method { x: number; go: () => void }
type Result = { ok: true; value: number } | { ok: false; error: string };
interface Extra { a: number; other?: string }
declare const anything: any;
declare const unsure: unknown;
declare const plain: Plain;

Point.prototype.go = () => {}; // ban: changing a prototype
Math.max = () => 0; // ban: changing a global
new Point().go = () => {}; // ban: replacing a method
export const posing: Point = { x: 1, go: () => {}, toString: () => "no point" }; // ban: an object in the place of a class
Object.defineProperty(plain, "a", { value: 1 }); // ban: members made by code
export const lazy = { get a() { return 1; } }; // ban: accessors in object literals
anything.go(); // ban: using an `any`
export const text: string = anything; // ban: a value only said to be something simple
export const shape: Plain = anything; // ban: `any` or `unknown` as an object
export const call: () => void = anything; // ban: a value only said to be a function
export const either = anything ? 1 : 2; // ban: truth of an `any`
export const claimed = unsure as Plain; // ban: `any` or `unknown` as an object
export const there = plain.b!; // ban: `!`
export const one = (xs: string[]) => xs[1]; // ban: index outside an array
export const key = (xs: Record<string, string>) => xs["a"]; // ban: key that is not there
export const wide: Wide = plain; // ban: one object, two writable types
interface Tag { tag: string }
interface Label { tag: string | number }
export const label = (tag: Tag) => {
  const same: Label = tag; // ban: one object, written as another type
  same.tag = 1;
};
interface Tap { x: number }
interface Press { key: string }
class Taps { on(e: Tap) {} off(e: Tap) {} }
interface Taker { on(e: Tap | Press): void }
interface Leaver { off(e: Tap | Press): void }
export const taker = (taps: Taps) => {
  const all: Taker = taps; // ban: a method given what it does not take
  all.on({ key: "a" });
};
export const leaver = (taps: Taps): Leaver => taps; // ban: a method that takes less than its place gives
export const copied = { ...plain }; // ban: copying what the type does not show
for (const name in plain) console.log(name); // ban: `for in`
export const shown = `${plain}`; // ban: objects made into text or numbers
export const own = `${new Point()}`;
export const equal = (a: string, b: string) => a == b; // ban: `==` and `!=`
export const absent = (a: string | null) => a == null;
export const less = (a: string | number, b: number) => a < b; // ban: arithmetic on other than numbers
export const some = (n: number) => n ? 1 : 2; // ban: truth of a number
export const filled = (s: string) => s ? 1 : 2; // ban: truth of a text
export const given = (p?: Plain) => p ? 1 : 2; // ban: truth of an object
export const perhaps = () => unsure ? 1 : 2; // ban: truth of an `unknown`
export const dropped = (p: Plain) => { delete p.b; }; // ban: `delete`
export function old() { return arguments.length; } // ban: `arguments`
export async function wait() {}
wait(); // ban: a promise dropped without a word
void wait(); // ban: a promise nobody waits for
class Only { a = 1; }
export const listed: Extra = new Only(); // ban: a view that can stop being true
export const readOnly: { a: number; readonly other?: string } = new Only(); // ban: a new object without an optional member of its place
export const reached = (o: Only): { a: number; readonly other?: string } => o; // ban: an optional member the source does not mention
interface Loose { a?: number; b?: string }
export const loose = (p: Plain): Loose => p; // ban: a required member as an optional one
export const settled = (p: { ok: boolean }): { readonly ok: true } | { readonly ok: false } => p; // ban: a view that can stop being true
export const items = (p: any[]): string[] => p; // ban: `any` or `unknown` as an object
export const written = (p: Readonly<Plain>): Plain => p; // ban: writing where the source is readonly
export const moved = (p: Point): Method => p; // ban: writing where the source is readonly
class Getter { get a() { return 1; } }
export const run = (p: Getter): Readonly<Wide> => p; // ban: a class's accessor where the type shows data
export const sized = (s: string): { readonly length: number } => s; // ban: a view the algebra does not take
export function checked(r: { ok: boolean; value: number; error: string }) {
  if (r.ok === true) keep(r as { ok: true; value: number; error: string }); // ban: an object said to be one that nothing tells
}
declare function keep(r: Result): void;
export const right = (r: Result) => (r as { ok: true; value: number }).value; // ban: an object said to be a narrower one

let word: string | undefined = "a";
function forget() { word = undefined; }
export function use() {
  if (word !== undefined) {
    forget();
    return word.length; // ban: absence that was tested before other code ran
  }
  return 0;
}
let mixed: string | number = "a";
function mix() { mixed = 1; }
export function length() {
  if (typeof mixed === "string") {
    mix();
    return mixed.length; // ban: another fact that was tested before other code ran
  }
  return 0;
}
export const named = (s: string) => s || "none"; // ban: truth of a text; `||` on a text or a number
export const made = () => class { a = 1; }; // ban: a class made in a function
export function former() { var a = 1; return a; } // ban: `var`, labels and `debugger`
export const later = () => import("./other"); // ban: `import()`
function mark(target: unknown, context: unknown) {}
@mark class Marked {} // ban: a decorator
class DecoratedMembers {
  @mark method() {} // ban: a decorator
  @mark static field = 1; // ban: a decorator
  @mark get size() { return 1; } // ban: a decorator
  @mark set amount(n: number) {} // ban: a decorator
  @mark accessor value = 1; // ban: a decorator
}
class Counter { count = 0; add(n: number) { return this.count += n; } one() { return 1; } }
export function taken(counter: Counter, held: { add(n: number): number }) {
  const { add } = counter; // ban: a method taken from its object
  const other = held.add; // ban: a method taken from its object
  const every = [1].map(counter.add); // ban: a method taken from its object
  const resolve = Promise.resolve; // ban: a method taken from its object
  const free = [counter.one, Math.max, add.bind(counter)];
  return counter.add === add && typeof counter.add;
}
class Gauge { level: number; constructor() { this.show(); this.level = 1; } show() {
  return this.level; // ban: a value read before it is there
} }
class Linked { name: string; first = "a"; second = this.first; me = this; constructor() {
  Object.freeze(this); // ban: a value read before it is there
  this.name = "a";
  Object.freeze(this);
} }
let port: number;
export function open() {
  return port; // ban: a value read before it is there
}
port = 80;
function isText(x: unknown): x is string { return typeof x === "string"; }
function lie(x: unknown): x is string { return true; }
export const shown = (x: unknown) => isText(x);
export const said = (x: unknown) => lie(x); // ban: a type test that the program wrote
function pick(a: string): string; function pick(a: number): number; function pick(a: unknown): unknown { return a; }
export const picked = () => pick("a"); // ban: what an overload promises
export function holes(list: number[], at: number) {
  list[list.length] = 1;
  list.length = 0;
  list[at] = 1; // ban: an array with an item left out
  list.length = at; // ban: an array with an item left out
  return [new Array<number>(3).fill(0),
    new Array<number>(3)]; // ban: an array with an item left out
}
export function tuple(pair: [number, number], open: [string, ...number[]]) {
  open.push(1);
  pair.push(3); // ban: a tuple whose length changes
  pair.length = 0; // ban: a tuple whose length changes
}
enum Color { Red = 1 }
export const color = (n: number): Color => n; // ban: a number as one of an enum
export const written = (x: { a: number } | undefined) => JSON.stringify(x); // ban: what the library leaves out
const thenable = { id: 1, then(done: () => void): void { done(); } };
export const plain: { readonly id: number } = thenable; // ban: a hook that the type hides
export const joined: (...parts: string[]) => string = (first: string) => first; // ban: a function that needs more than its place gives
export const loose: (...parts: any[]) => string = (first: string) => first;
export const long = (list: string[]) => {
  const n: number = list[0]?.length; // ban: index outside an array
  return n;
};
class Definite { value!: string; }
export const unfinished = () => new Definite(); // ban: a value read before it is there
export const looser = (pair: [number, number]) => {
  const list = pair as number[]; // ban: one object, written as another type
  list.push(3);
};
export const valuesOf = (x: { a: number }) => Object.values(x); // ban: copying what the type does not show
export const over = (more: Record<string, unknown>) => ({ size: 1, ...more }); // ban: copying what the type does not show
export const pieces = "a-b".split(/(-)|(x)/); // ban: what the library leaves out
export const whole = "a-b".split(/(-)/);
export const held: { add: (n: number) => number } = new Counter(); // ban: a method taken from its object
"  ok".trimLeft(); // ban: the Annex B library
/]/.test("]"); // ban: Annex B syntax; unsupported regular expression
"abcd".substr(1, 2); // ban: String.prototype.substr
new SharedArrayBuffer(4).byteLength; // ban: shared memory and atomic operations
Atomics.load(new Int32Array(1), 0); // ban: shared memory and atomic operations
with ({}) {} // ban: `with`
if (true) function example() {} // ban: Annex B syntax
try {} catch (reason) { var reason; } // ban: Annex B syntax; `var`, labels and `debugger`
const custom = { substr() { return 1; } };
custom.substr();
new RegExp("a(b"); // ban: unsupported regular expression
// spec: CMP-HIL-005(3)
function skipped(a: boolean | undefined, b: 0 | 1): 1 {
    if (a ?? (b !== 1)) return 1;
    return b; // ban: a literal that a condition did not establish
}
