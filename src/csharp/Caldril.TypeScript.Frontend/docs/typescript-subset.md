# The TypeScript subset: a guide for writing generators

This guide explains which TypeScript the Caldril compiler (`caldril-compile`, Caldril.TypeScript.Frontend)
accepts, which it refuses and what to write instead. It gives the common compile errors with
their fixes and one short supported pattern per feature.

It is a summary. The authority is the specification: `spec/40-compiler/28-from-the-hil-to-the-vm.html`
in caldril-system for the levels and what each refuses, and the profile,
`engineering/typescript-evolution/phase-3/03-profile.html`, for the layout of what a library
publishes. This file ships with the compiler as `docs/typescript-subset.md`, so it matches the
compiler it ships with.

The patterns below are the compiler's own test programs (`SubsetGuideTests`).

## The idea in one paragraph

You get TypeScript's type system: structural interfaces, generics and constraints, inference,
narrowing, unions, literal types, `keyof`, mapped and conditional types, and the utility types.
What is accepted behaves as in JavaScript, apart from the differences listed below. You do not get JavaScript's dynamic runtime:
an object has the members its type declares, nothing is added or deleted at run time, and there
are no changed prototypes and no reflection.

## Levels

A compile is at level 2, 3 or 4 (`caldril-compile compile --level`). Without the option it is at level 4. Each level refuses what
the one before it does, and more. Level 1 is JavaScript, which `caldril-compile` does not compile.

| Level | What it refuses |
|---|---|
| 2 | What makes a type untrue or needs a JavaScript engine: `any` in use, `==`, `delete`, `for…in`, decorators, prototypes, `arguments`, accessors in object literals, classes made in functions |
| 3 | Also what has a plainer way to be written: `var`, labels and `debugger` |
| 4 | Also whatever levels 2 and 3 check while the program runs: `x!`, an index that may be outside the array, a key that may be missing, a cast or a type predicate that nothing proves. Also `import()`, JSX and a promise left unawaited |

At levels 2 and 3 a failed check is a trap, which ends the run. At level 4 the program has to show the fact in its source: test the value, and
throw an error that names what is missing. Use a default such as `xs[i] ?? 0` only where 0 is the right answer for a missing value,
because it hides missing data. The compiler never tries a lower level when one refuses a program.

## Kinds of refusal

- **Not in Caldril at the level**: "`<use>` is not in Caldril at level 4. `<what to write instead>`".
- **Not built yet**: "Caldril cannot yet compile `<use>`. `<a way round it>`". The form is allowed in principle.
- **Left to a library**: "`<feature>` is not available yet and will come as a library. `<what to do now>`".
- **TypeScript's own errors**, whose `TS` code begins the message. The program is checked with `strict` and the standard
  library declarations of TypeScript, so a browser global such as `fetch` is a known name, and its use is refused by the first kind.

## Features at a glance

"In" means at every level unless the notes say otherwise.

| Feature | Status | Notes |
|---|---|---|
| Classes: fields, constructors, methods, inheritance, `super`, `abstract`, `static`, `#private`, accessors, parameter properties | In | `override` is optional. A plain object is not an instance of a class: construct it with `new`. |
| Interfaces and type aliases | In | Structural. A class can `implements` an interface. |
| Generics: classes, functions, methods, constraints, inference | In | A generic class can be imported and extended. Async functions and generators can be generic. |
| Closures and arrow functions | In | Captured `let` variables are shared, as in TypeScript. |
| Default, optional and rest parameters | In | |
| Destructuring (object, array, nested, defaults, rest) | In | A default stands for `undefined`, not for `null`. At level 4 an item or key that may be missing needs a default. |
| Spread of arrays, call arguments, object fields | In | Not of an `any`. |
| `enum`, `const enum` | In | The enum object and its reverse map (`E[0]`) too. At level 4 a plain number is not taken for a member. |
| `async`/`await`, `Promise<T>` and its `then`, `catch`, `finally`, `all`, `allSettled`, `any`, `race`, `resolve`, `reject`, `new Promise(...)` | In | A call whose promise is dropped is refused; `void save()` marks it as meant at levels 2 and 3. At level 4, await it. |
| `try`/`catch`/`finally`, `throw`, `using`, `await using` | In | Any value can be thrown. Prefer an `Error`. |
| ES modules over the project's files | In | See "Projects and imports". |
| Pinned generator composition | In, checked | Both forms of `compose` reject an unconditional top-level call with a proven ineligible construction. RILL0351 warns at other call sites when the class is known. The provider checks eligibility at run time (profile §8.6 and §8.8). |
| Unions, narrowing by `typeof`, `instanceof`, `in`, discriminants | In | Check again after a call that could change the value, or keep it in a `const`. |
| `unknown` | In | Narrow it before use. |
| `ArrayBuffer`, typed arrays, `DataView` | In | At level 4 a write needs an index shown to be inside the view. Not `SharedArrayBuffer` or `Atomics`. |
| `Map`, `Set`, `WeakMap`, `WeakSet`, `WeakRef`, `Record<string, T>`, arrays, tuples | In | Arrays have no holes. A tuple keeps its length. |
| Getters and setters on classes | In | Not in object literals. An interface that shows one as data must declare the accessor. |
| Template literals, tagged templates | In | |
| `as` casts, `x!`, user type predicates | Checked at levels 2 and 3, out at 4 | Test with `typeof`, `instanceof`, `in` or a discriminant. A cast that nothing could check is out at every level. |
| `any` | Out in use | `any` may be declared, but reading a member, calling it, arithmetic, conditions and spreads on it are refused. Give it a type, or take it as `unknown` and narrow it. |
| `var`, labels, `debugger` | Out from level 3 | Use `let` or `const`, and return from a helper instead of a labelled `break`. |
| `==`, `!=` | Out, except with `null` | `x == null` tests for `null` and `undefined`. |
| Conditions on a number or text (`if (n)`, `if (s)`) | In | `0`, `NaN` and `""` are false, as in JavaScript. |
| `\|\|` on a number or text | In | It replaces `0` and `""` too, as in `a.n - b.n \|\| a.s.localeCompare(b.s)`. Use `??` to replace only what is absent. |
| `for…in` | Out | `for (const key of Object.keys(o))`. |
| `delete`, adding undeclared members | Out | Use a `Map` and its `delete`, or an optional member set to `undefined`. |
| Index signatures in interfaces (`{ [k: string]: T }`) | In | A dictionary, as `Record<string, T>` is. |
| Generators, async generators, `yield`, `for await…of` | In | A generator runs as its values are asked for. |
| `bigint` | In | Never mixed with `number` in arithmetic: convert with `BigInt(n)` or `Number(b)`. |
| Regular expressions | In | Named groups, lookaround, sticky and global patterns with `lastIndex`, and `\p{…}` with the `u` flag. Without backreferences, the `v` flag and inline flags. |
| `Date` | In, UTC | `new Date()` and `Date.now()` need the `clock` grant. The local getters give UTC, with offset 0. An unreadable date is an Invalid Date. |
| `Math.random` | In | The host gives the seed of the run, which fixes the numbers: `caldril-run --seed <n>` repeats a run, and without the option each run has numbers of its own. Not for secrets. |
| `localeCompare` without a locale | In | One fixed order on every machine: letters, then accents, then lower case before upper. Only equal texts give 0. |
| `localeCompare` with a locale, `Intl`, `Temporal`, `normalize` | Left to a library | Pass formatted or normalized text in, or use a declared service. |
| Browser globals: `document`, `fetch`, `performance`, `btoa`, `atob`, `TextEncoder`, `structuredClone` and the rest | Out | Take the value as an input or from a declared, granted service. For UTF-8, `encode` from `caldril:utf8`. |
| `setTimeout`, `setInterval` and their `clear` functions | In | The program needs the `clock` grant. |
| `JSON.parse`, `JSON.stringify` | In | `parse` gives `any`: take it as `unknown` and narrow it. `stringify` takes a replacer and an indent, calls `toJSON`, and leaves out `private` and `protected` fields. |
| `Object.keys`, `values`, `entries`, `fromEntries`, `hasOwn`, `assign` | In | `Object.assign` writes only members that the target declares. |
| `Object.defineProperty`, `Object.create`, `Proxy`, `Reflect`, `eval`, `new Function`, changing a prototype | Out | |
| `namespace` | In | |
| Classes declared inside functions, a base class chosen at run time | Out | Declare the class at module scope. |
| `arguments`, `with` | Out | Use a rest parameter. |
| Standard decorators and `experimentalDecorators` | Out | A decorator can replace a class or member during loading. Even one returning nothing can keep and call the original. Write the call in the method or use a table for registration. |
| `import()`, JSX | Out at level 4 | Use a static import, and call the factory. |
| npm packages, `node_modules`, `package.json`, `tsconfig`, CommonJS, `require` | Out | Modules come from the project manifest (`.rproj`). |

At a call such as `Generators.compose(new Part())`, a composition diagnostic names
the generator and the failed rule. The built-in rule requires a local base chain,
implicit parameterless construction and no instance fields beyond the optional
public readonly inputs field. Its initializer must be stable and may only read
constants whose values are independent of shared array or object storage.
RILL0351 includes the class's file and line and can follow one call to a factory
defined in the project. This includes an instance method on an exported class
with no subclass in the project, when the call resolves to a single implementation
there. The warning applies inside functions and methods and in unreachable code.
`caldril-compile` still succeeds and emits the module when it reports only warnings.

TypeScript source files must use well-formed UTF-8, with an optional leading byte-order mark.
RMOD debug spans map traps to byte ranges in the original source, counting that mark.
For standalone TypeScript input to `caldril-compile`, the stored source name is the basename.
For basenames, `caldril-debug` looks in explicit `--source-path` directories before looking beside the RMOD.
The ranges cover direct throws and the instructions that join and resume an
`await`. A host with the corresponding source text can resolve each range to a line.

## Runtime rules that differ from JavaScript

These are rules of this platform, not bugs. Write code that does not depend on the JavaScript
behaviour.

- **An index or key that is not there is refused or traps.** Levels 2 and 3 stop the run at `xs[i]`, `s[i]` or `d[k]` when
  nothing is there. Level 4 refuses the read unless the source shows that it is there or handles its absence: `xs[i] === undefined`,
  `xs[i]?.name`, `xs[i] ?? 0`, `if (xs[i])`, `xs.at(i)`, or a loop bounded by `xs.length`. For a dictionary,
  test `k in d` first or declare `Record<string, T | undefined>`. Grow an array with `push`.
- **A regex group that took no part reads as `undefined`**, though its type is `string`. It is read as an index is: write `m[2] ?? ""`.
- **A binding or field read before it has a value** traps at levels 2 and 3, and is refused at level 4.
- **A method that uses `this` keeps no receiver when it is taken from its object.** Calling it alone fails, and level 4 refuses to take it. Write
  `x => counter.add(x)`.
- **Numbers give the same bits everywhere.** `**` and
  `Math.pow` use the VM's fdlibm `pow`, identical on every platform, so `10 ** -4` prints
  `0.00009999999999999999`. Results are bit-identical in the browser, native and .NET.
- **An async function runs its body at the call, up to its first suspension**, as in JavaScript. A failure that nobody
  awaits fails the run.
- **`console.log` prints public fields only**, and `JSON.stringify` writes public fields only.
- **Program bugs trap, bad input throws.** A failed check at level 2 or 3, or running
  out of the call-depth or memory budget, ends the run and cannot be caught. Expected failures
  thrown by the library (`RangeError` from `toFixed(200)`, `reduce` of an empty array without a
  seed) are ordinary errors that `catch` can handle.
- **Libraries initialize by their import graph.** Two libraries that both do something when they are loaded, and neither
  of which imports the other, are refused, since nothing orders them. Keep generator files free of top-level effects.

## Supported patterns

One short program per feature. Each compiles and runs as written.

### Classes, inheritance, abstract members, accessors, private fields, statics

```ts
abstract class Shape {
  constructor(readonly name: string) {}
  abstract area(): number;
  describe(): string {
    return `${this.name}: ${this.area().toFixed(2)}`;
  }
}

class Circle extends Shape {
  static readonly UNIT = 1;
  #radius: number;
  constructor(radius: number) {
    super("circle");
    this.#radius = radius;
  }
  get radius(): number { return this.#radius; }
  set radius(r: number) { this.#radius = r; }
  override area(): number { return Math.PI * this.#radius * this.#radius; }
}

const c = new Circle(Circle.UNIT);
c.radius = 2;
console.log(c.describe(), c instanceof Shape);
```

### Interfaces and optional members

```ts
interface Part {
  readonly id: string;
  length: number;
  note?: string;
}

class Rod implements Part {
  note?: string;
  constructor(readonly id: string, public length: number) {}
}

function total(parts: readonly Part[]): number {
  let sum = 0;
  for (const p of parts) sum += p.length;
  return sum;
}

const parts: Part[] = [new Rod("r1", 10), { id: "r2", length: 5, note: "spare" }];
console.log(total(parts), parts.map(p => p.note ?? "none").join(","));
```

### Generics

```ts
class Stack<T> {
  private items: T[] = [];
  push(item: T): void { this.items.push(item); }
  pop(): T | undefined { return this.items.pop(); }
  get size(): number { return this.items.length; }
}

function largest<T>(xs: readonly T[], key: (x: T) => number): T | undefined {
  let best: T | undefined = undefined;
  let bestKey = -Infinity;
  for (const x of xs) {
    const k = key(x);
    if (k > bestKey) { best = x; bestKey = k; }
  }
  return best;
}

const s = new Stack<string>();
s.push("a");
s.push("b");
console.log(s.size, s.pop() ?? "", largest([3, 9, 4], x => x) ?? 0);
```

A generic interface is one runtime interface whatever its type arguments. A property, method
parameter or result whose type uses a type parameter has one fixed representation in every
instantiation, and each value read, written or passed through it is converted by a checked
conversion. So a value, or an array of values, passes between closed and generic code as it is:
the elements of an array could not be converted one by one.

### Closures

```ts
function counter(start: number): () => number {
  let n = start;
  return () => {
    n += 1;
    return n;
  };
}

const next = counter(10);
next();
console.log(next());

const scale = (k: number) => (x: number) => x * k;
console.log([1, 2, 3].map(scale(2)).join(","));
```

### Generators

```ts
function* spacing(count: number, pitch: number): Generator<number> {
  for (let i = 0; i < count; i += 1) yield i * pitch;
}

for (const x of spacing(3, 25)) console.log(x);
console.log([...spacing(4, 10)].join(","));
```

### Destructuring

```ts
interface Box { width: number; height: number; label?: string }

function area({ width, height }: Box): number {
  return width * height;
}

const box: Box = { width: 2, height: 3 };
const { label = "unnamed", ...size } = box;
const [first, ...rest] = [1, 2, 3];
const pairs: [string, number][] = [["a", 1], ["b", 2]];
for (const [key, value] of pairs) console.log(key, value);
console.log(area(box), label, size.width, first, rest.length);
```

### Spread and rest parameters

```ts
interface Settings { width: number; height: number; depth: number }

const defaults: Settings = { width: 10, height: 20, depth: 5 };
const custom: Settings = { ...defaults, depth: 8 };
const xs = [1, 2];
const ys = [...xs, 3, ...xs];

function sum(...values: number[]): number {
  return values.reduce((a, b) => a + b, 0);
}

console.log(custom.depth, ys.join(","), sum(...ys));
```

### Enums

```ts
enum Axis { X, Y, Z }
enum Unit { Mm = "mm", Inch = "in" }

function label(a: Axis): string {
  switch (a) {
    case Axis.X: return "x";
    case Axis.Y: return "y";
    case Axis.Z: return "z";
  }
}

const allAxes = [Axis.X, Axis.Y, Axis.Z];
console.log(allAxes.map(label).join(""), Unit.Mm, Axis.Z);
```

### Async and tasks

```ts
async function measure(name: string): Promise<number> {
  return name.length;
}

async function main(): Promise<void> {
  const one = await measure("bolt");
  const all = await Promise.all([measure("a"), measure("bb"), measure("ccc")]);
  const [size, label] = await Promise.all([measure("nut"), Promise.resolve("M8")]);
  console.log(one, all.join(","), size + 1, label);
}

await main();
```

### Exceptions

```ts
class ValidationError extends Error {
  constructor(readonly field: string, message: string) {
    super(message);
  }
}

function check(width: number): number {
  if (width <= 0) throw new ValidationError("width", "must be positive");
  return width;
}

try {
  check(-1);
} catch (e) {
  if (e instanceof ValidationError) {
    console.log(e.field, e.message);
  } else {
    throw e;
  }
} finally {
  console.log("checked");
}
```

### Unions and narrowing

```ts
type Shape =
  | { kind: "circle"; r: number }
  | { kind: "rect"; w: number; h: number };

function area(s: Shape): number {
  switch (s.kind) {
    case "circle": return Math.PI * s.r * s.r;
    case "rect": return s.w * s.h;
  }
}

function show(v: number | string | undefined): string {
  if (v === undefined) return "none";
  if (typeof v === "number") return v.toFixed(1);
  return v;
}

console.log(area({ kind: "rect", w: 2, h: 3 }), show(2), show("x"), show(undefined));
```

### Absence: `?.` and `??`

```ts
interface Node { value: number; next?: Node }

function lastValue(n: Node | undefined): number {
  let cur = n;
  while (cur?.next) cur = cur.next;
  return cur?.value ?? -1;
}

const list: Node = { value: 1, next: { value: 2 } };
console.log(lastValue(list), lastValue(undefined));
```

### `unknown`

```ts
function describe(v: unknown): string {
  if (typeof v === "number") return `number ${v}`;
  if (typeof v === "string") return `string ${v}`;
  if (v instanceof Error) return `error ${v.message}`;
  return "something else";
}

console.log(describe(1), describe("a"), describe(new Error("e")));
```

### Map, Set and Record

```ts
const stock = new Map<string, number>();
stock.set("bolt", 4);
stock.set("nut", 10);
stock.set("bolt", (stock.get("bolt") ?? 0) + 1);

const tags = new Set<string>(["steel", "m6"]);
const prices: Record<string, number> = { bolt: 0.5 };
prices["nut"] = 0.1;

for (const [name, count] of stock) console.log(name, count);
console.log(tags.has("m6"), prices["nut"] ?? 0, Object.entries(prices).length);
```

`Map` and `Set` are the TypeScript runtime library's own tables. Keys compare as `===` does, except
that NaN equals NaN, so every NaN is one key: a keyed collection needs an equivalence, and under
`===` alone a NaN key could be set but never found or removed. Iteration visits entries in
insertion order as they stand when it reaches them.

### JSON and dictionaries

```ts
interface Part { id: string; length: number }

function write(parts: readonly Part[]): string {
  return JSON.stringify(parts);
}

function readLength(text: string): number {
  const value: unknown = JSON.parse(text);
  if (typeof value === "object" && value !== null && "length" in value && typeof value.length === "number")
    return value.length;
  throw new Error("a length is expected");
}

const lengths: Record<string, number> = { bolt: readLength("{\"length\": 20}") };
lengths["nut"] = 5;
console.log(JSON.stringify(lengths), Object.keys(lengths).length, write([{ id: "r1", length: 10 }]));
```

### Regular expressions

```ts
const size = /^M(\d+)(?:x(\d+))?$/;

function describe(name: string): string {
  const match = name.match(size);
  if (match === null) return "not a thread";
  return `diameter ${match[1] ?? ""}, length ${match[2] ?? "any"}`;
}

console.log(describe("M6x20"), "|", describe("M8"), "|", describe("bolt"));
console.log("a1b22".replace(/\d+/g, digits => `<${digits}>`));
```

### Bytes

```ts
const buffer = new ArrayBuffer(8);
const header = new DataView(buffer);
header.setUint32(0, 0x89504e47);
const body = new Float32Array(buffer, 4, 1);
body[0] = 1.5;

console.log(new Uint8Array(buffer, 0, 4).join(" "), header.getFloat32(4, true), body.length);
```

### Modules

A project of three files (its manifest is under "Projects and imports" below).

```ts
// types.ts
export interface GearSpec {
  teeth: number;
  module: number;
}

// gear.ts
import type { GearSpec } from "./types.ts";

export const DEFAULT_MODULE = 2;

export function pitchDiameter(spec: GearSpec): number {
  return spec.teeth * spec.module;
}

// main.ts
import type { GearSpec } from "./types.ts";
import { DEFAULT_MODULE, pitchDiameter } from "./gear.ts";

const spec: GearSpec = { teeth: 20, module: DEFAULT_MODULE };
console.log(pitchDiameter(spec));
```

## Common compile errors and their fixes

Diagnostics print as `error RILL0400 [file.ts@offset+length]: message`. `RILL0400` is a refusal of the level or a
TypeScript checker error, whose `TS` code begins the message. `RILL0350` is mostly a form that is not built yet.
`caldril-compile fix app.rproj` lists the edits that repair a program's errors, each checked by compiling the edited program, and
`caldril-compile fix app.rproj --all` applies those that keep its meaning.

The messages below are those of level 4. "…" stands for "is not in Caldril at level 4."

| You wrote | The compiler says | Write instead |
|---|---|---|
| `function f(x) {…}` | `TS7006: Parameter 'x' implicitly has an 'any' type.` | Annotate every parameter: `function f(x: number)`. |
| `var n = 1;` | `A var declaration … Use let or const and declare the binding before its first use.` | `let n = 1;` |
| `a == b`, `a != b` | ``Loose equality (`==` or `!=`) … Use === or !==.`` | `a === b`, `a !== b` |
| `xs[i]` | `An indexed read that assumes the position exists … Use items.at(index) and handle undefined before reading the item.` | `const x = xs[i]; if (x === undefined) throw new Error("no item " + i);`, or a `for…of` loop. |
| `xs[i] = v` | `An array operation that can leave a hole … Initialize every item. Use push to append or write an existing index.` | `xs.push(v)`, or test `i < xs.length` first. |
| `record[key]` | `A lookup that assumes the key exists … Check key in object before reading object[key], or handle undefined at the read.` | `const v = record[key]; if (v === undefined) throw new Error("no " + key);`, or a `Map` and its `get`. |
| `obj[key]` with `key: string` on an object that is not a dictionary | `TS7053: Element implicitly has an 'any' type because expression of type 'string' can't be used to index type '…'.` | Type the key as a union of member names (`"a" \| "b"` or `keyof typeof obj`), or use a `Record` or a `Map`. |
| `x!` | ``The non-null assertion operator `!` … Test for null and undefined first.`` | `if (x === undefined) throw new Error("x is missing");` |
| `value as Part` | `Asserting an object type without a distinguishing tag … Declare a discriminant and check it first.` | Test the fields with `in` and `typeof` and build a `Part`. |
| `function isPart(x: unknown): x is Part` that does not test every field | `Relying on a user-defined type predicate … Use an inline typeof or discriminant check.` | Test where the value is used. |
| `n * JSON.parse(text)` | ``Arithmetic on an unchecked `any` … Narrow the value first. Convert strings explicitly and handle bigint separately.`` | `const v: unknown = JSON.parse(text);`, then test `typeof v === "number"`. |
| `for (const k in obj)` | ``A `for...in` loop … Iterate over Object.keys with for of.`` | `for (const k of Object.keys(obj))` |
| `delete obj.x` | ``Deleting a property with `delete` … Use a Map with delete or assign undefined to an optional slot.`` | `obj.x = undefined`, or a `Map`. |
| `const p: Point = { x: 1, y: 2 }` where `Point` is a class | `Using a plain object as a class instance … Construct an instance with new.` | `new Point(1, 2)`, or make `Point` an interface. |
| `[1, , 3]` | `An omitted array element … Use a dense list with a presence tag or store the present indices separately.` | Write every element. |
| `save();` where `save` is async | `Ignoring a promise without handling it … Await the promise or use void to mark an intentional discard.` | `await save();` |
| `if (this.node !== undefined) { run(); this.node.next; }` | `Relying on an earlier null check across a possible change … Save the checked value in a const before the call.` | `const node = this.node;`, then test and use `node`. |
| `/(a)\1/` | `This regular expression … Compare the captures after the match instead of using a backreference.` | Match two groups and compare them. |
| `s.substr(1, 2)` | `String.prototype.substr … Use slice with an end position.` | `s.slice(1, 3)` |
| `a.localeCompare(b, undefined)` | `Using the host's default collation … Leave the locale out for the fixed order.` | `a.localeCompare(b)` |
| `fetch(url)` | `Ambient fetch access … Supply the response as input or use a declared, granted network service.` | Take the text as an input. |
| `arguments.length` | ``The implicit `arguments` object … Declare a rest parameter.`` | `function f(...args: number[])` |
| `@log class A {}` | `Applying a decorator … Write the call in the method or use a table for registration.` | Call the function. |

## Projects and imports

A project is a `.rproj` manifest; there is no `package.json`, `tsconfig` or `node_modules`.

```yaml
module: Gears
language: typescript
main: main.ts
files:
  main.ts
  types.ts
  gear.ts
```

- Without a manifest, `caldril-compile compile main.ts` takes `main.ts` as the program file and adds the
  files its relative imports name, and theirs, resolved as below; they stay inside
  `--source-root`, or else `main.ts`'s directory (CMP-SOURCE-003(4)).
- `main:` names the program file. Without it, `caldril-compile compile` publishes a library object (`.rhil`).
  Other projects list that object under `references:` or pass it with `-r`. The compiler links
  the program and its libraries into one executable module (`.rmod`). Recompile older libraries
  from source before importing them (CMP-SOURCE-005).
- A relative import names a listed file: `"./gear.ts"`, or `"./gear"` or `"./gear.js"` for the
  same file. Without `.ts`, the file `gear.ts` is tried before the directory's `gear/index.ts`;
  only listed files are candidates, and a path that leaves the project names none (profile
  section 8.1).
- A bare import names a referenced TypeScript library's file: `"Units/length.ts"` or `"Units/length"` for a file of the library `Units`, found as a
  relative import finds one. The longest referenced module name that begins the import is its module.
- Five files of the runtime library need no reference: `"caldril:fs"` (files),
  `"caldril:args"` (the program's arguments), `"caldril:clock"`
  (`nowMs()`), `"caldril:console"` (input, and output without a newline) and
  `"caldril:utf8"` (text to and from bytes). The first four need the `fs`, `args`,
  `clock` and `console` grants, and a failure throws an `Error` that names the operation.
- A project references TypeScript libraries only: any other module, a TypeScript program included, is refused.
- `import type` (or `import { type T }`) says that an import is only used in types. It is not required.
- Each file is its own scope and only exported names are visible elsewhere. An importer reads an
  exported `let` live but cannot assign it.
- `import * as m from "./m.ts"` supplies the file's read-only namespace object.
