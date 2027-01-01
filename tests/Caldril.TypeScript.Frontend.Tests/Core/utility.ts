//# level 3 no infer, a no infer parameter is carried as its type
function choose<T extends string>(options: T[], initial: NoInfer<T>): T {
  for (const option of options) if (option === initial) return option;
  return options[0];
}
class Cell<T> {
  constructor(public value: T) {}
  set(value: NoInfer<T>): void { this.value = value; }
}
function fill<T>(xs: T[], d: NoInfer<T>, n: number): T[] {
  const out: T[] = [...xs];
  while (out.length < n) out.push(d);
  return out;
}
function pad<U>(xs: U[], d: U): U[] { return fill(xs, d, 3); }
const colour = choose(["red", "green"], "green");
const cell = new Cell(1);
cell.set(2);
console.log(`${colour} ${cell.value} ${pad([1], 0).join(",")} ${pad(["a"], "z").join(",")}`);
//= green 2 1,0,0 a,z,z

//# no infer, awaiting a no infer promise gives its result
function hold<T>(x: T): NoInfer<T> { return x; }
async function one(): Promise<number> { return 1; }
async function f(): Promise<number> { return hold(one()); }
console.log(await f());
//= 1

//# `Partial`, `Required`, `Readonly`, `Pick`, `Omit`, `Record`, `Extract`, `Exclude`, `ReturnType`, `Parameters` and `NonNullable` compute checker types.
interface Part { a: number; b?: string; }
function make(n: number): number { return n; }
const partial: Partial<Part> = { a: 1 };
const required: Required<Part> = { a: 1, b: "b" };
const fixed: Readonly<Part> = { a: 1 };
const picked: Pick<Part, "a"> = { a: 1 };
const omitted: Omit<Part, "b"> = { a: 1 };
const record: Record<"a", number> = { a: 1 };
const extracted: Extract<"a" | 1, string> = "a";
const excluded: Exclude<"a" | "b", "a"> = "b";
const result: ReturnType<typeof make> = make(1);
const parameters: Parameters<typeof make> = [1];
const present: NonNullable<string | null> = "a";
console.log(partial.a, required.a, fixed.a, picked.a, omitted.a, record.a, extracted, excluded, result, parameters[0], present);
//= 1 1 1 1 1 1 a b 1 1 a

//# A fixed set of identifier properties uses the ordinary shape rules.
interface Part { a: number; b: number; }
function read(part: { a: number; b: number }): string { return `${part.a} ${part.b}`; }
const part: Required<Partial<Part>> = { a: 1, b: 2 };
console.log(read(part));
//= 1 2

//# type '"mÉnu"' is not assignable to type '"ménu"'
const wrong: Lowercase<"mÉnu"> = "mÉnu";
//! TS2322

//# level 4 A union cannot depend on an uppercase mapping that differs at run time
type T = Uppercase<'a' | 'ɤ'>; const c: T = 'A'; console.log(c);
//! literal-case-mapping

//# level 4 Generic template casing must agree with the runtime
type T<S extends string> = Uppercase<`x${S}`>; const c: T<'ɤ'> = 'Xɤ'; console.log(c);
//! literal-case-mapping

//# variance and utility, string mapping uses pinned casing
type Label<S extends string> = Capitalize<Lowercase<S>> | Uncapitalize<Uppercase<S>>;
const a: Label<"mÉnu"> = "Ménu";
const b: Label<"mÉnu"> = "mÉNU";
const c: Capitalize<"ßé"> = "SSé";
const d: Uncapitalize<"𐐀A"> = "𐐨A";
const e: Lowercase<"AΣ ΑΣΒ İ"> = "aς ασβ i̇";
const f: Uppercase<"ŉﬀ"> = "ʼNFF";
console.log(a, b, c, d, e, f);
//= Ménu mÉNU SSé 𐐨A aς ασβ i̇ ʼNFF

//# `Uppercase<S>` and `Lowercase<S>` apply TypeScript's conversion to the whole string literal.
const upper: Uppercase<"straße é"> = "STRASSE É";
const lower: Lowercase<"AÉ"> = "aé";
console.log(upper, lower);
//= STRASSE É aé

//# Lowercase applies the final sigma mapping.
const lower: Lowercase<"AΣʰ"> = "aςʰ";
console.log(lower);
//= aςʰ

//# `Capitalize<S>` and `Uncapitalize<S>` apply the corresponding full mapping to its first Unicode scalar alone and keep the rest of the text as it …
const several: Capitalize<"ßa"> = "SSa";
const first: Capitalize<"abC"> = "AbC";
const small: Uncapitalize<"ABC"> = "aBC";
const wide: Uncapitalize<"𐐀A"> = "𐐨A";
console.log(several, first, small, wide);
//= SSa AbC aBC 𐐨A

//# infer U extends C in a conditional type, where the constraint C is itself a conditional type
type T<X> = X extends (infer U extends string ? U : never) ? X : never;
//! TS2304

//# T comes from the other arguments
function pick<T extends string>(all: T[], first: NoInfer<T>): T { return first; }
console.log(pick(["red", "green"], "green"));
//= green

//# T comes from the other arguments (or the contextual result type)
function make<T>(first: NoInfer<T>): T[] { return [first]; }
const all: (number | string)[] = make(1);
all.push("a");
console.log(all.length);
//= 2

//# type 'string' is not assignable to type 'number'
const n: Awaited<Promise<number>> = "eight";
//! TS2322

//# variance and utility, awaited extracts the known task result
type Result = Awaited<Promise<Promise<number>> | string>;
const n: Result = 8;
console.log(n);
//= 8

//# `Awaited<T>` distributes over a union and recursively extracts the result of a profile `Promise`.
const n: Awaited<Promise<Promise<number>>> = 1;
const either: Awaited<Promise<number> | string>[] = [1, "a"];
console.log(n, either[1]);
//= 1 a

//# Other types keep their identity
interface Next { then: string; }
const next: Awaited<Next> = { then: "a" };
const list: Awaited<{ n: number }> = { n: 1 };
console.log(next.then, list.n);
//= a 1

//# type '(n
type Params = ConstructorParameters<(n: number) => number>;
//! TS2344

//# variance and utility, constructor utilities infer the closed signature
class Item { n: number; constructor(n: number) { this.n = n; } }
type Factory = new (n: number) => Item;
const args: ConstructorParameters<Factory> = [7];
const item: InstanceType<Factory> = new Item(args[0]);
console.log(item.n);
//= 7

//# `ConstructorParameters<C>` extracts the parameter tuple of a construct signature and `InstanceType<C>` extracts its result.
class Part { constructor(readonly n: number, readonly name: string) {} }
const parameters: ConstructorParameters<typeof Part> = [1, "a"];
const part: InstanceType<typeof Part> = new Part(parameters[0], parameters[1]);
console.log(part.n, part.name);
//= 1 a

//# A parameter tuple used as a value follows the fixed-tuple rules.
class Part { constructor(readonly n: number, readonly name: string) {} }
const parameters: ConstructorParameters<typeof Part> = [1, "a"];
const [n, name] = parameters;
const written: [number, string] = parameters;
console.log(written.length, name);
//= 2 a

//# level 4 Capitalize must agree with the runtime's first scalar conversion
const c: Capitalize<"ɤa"> = "ɤa";
console.log(c);
//! literal-case-mapping

//# level 4 An explicit literal can describe the runtime's Unicode mapping
const c: "Ɤa" = "Ɤa";
console.log(c, "ɤ".toUpperCase() + "a");
//= Ɤa Ɤa

//# A mapped type goes over written keys, and over the tags of a union
type S = { kind: "c"; r: number } | { kind: "s"; w: number };
type By = { [K in S["kind"]]: Extract<S, { kind: K }> };
const b: By = { c: { kind: "c", r: 1 }, s: { kind: "s", w: 2 } };
type Handlers = { [K in S["kind"]]: (x: Extract<S, { kind: K }>) => number };
const h: Handlers = { c: x => x.r, s: x => x.w * 2 };
function run(s: S): number { return s.kind === "c" ? h.c(s) : h.s(s); }
console.log(b.c.r, b.s.w, run(b.c), run(b.s));
type Opt = { readonly [K in "a" | "b"]?: number };
const o: Opt = { a: 1 };
function read(k: "a" | "b"): number { return o[k] ?? 0; }
enum E { A = "a", B = "b" }
const e: { [K in E]: number } = { [E.A]: 1, [E.B]: 2 };
const t: { [K in `x${"1" | "2"}`]: K } = { x1: "x1", x2: "x2" };
console.log(read("a"), read("b"), e[E.B], e.a, t.x2);
//= 1 2 1 4
//= 1 0 2 1 x2

//# An argument of a type alias is only named, so an array there is not held as its constraint
type First<T extends unknown[]> = T extends [infer H, ...unknown[]] ? H : never;
type Tail<T extends unknown[]> = T extends [unknown, ...infer R] ? R : [];
const h: First<[number, string]> = 1;
const t: Tail<[number, string, boolean]> = ["s", true];
type Id<T extends readonly { id: number | string }[]> = T[number]["id"];
const i: Id<{ id: number }[]> = 3;
console.log(h, t.length, t[0], i);
//= 1 2 s 3

//# `PropertyKey` names what a key can be, and an omission goes over each member of a union
type S = { kind: "c"; r: number } | { kind: "s"; w: number };
type Without<T, K extends PropertyKey> = T extends unknown ? Omit<T, K> : never;
function make(o: Without<S, "kind">): string { return "w" in o ? "s" : "c"; }
console.log(make({ w: 1 }), make({ r: 1 }));
//= s c

//# alone A class still holds an array as the constraint of its type parameter
class C<T extends (number | string)[]> { constructor(readonly v: T) {} add(): void { this.v.push("s"); } }
const xs: number[] = [1];
const c = new C<number[]>(xs);
//! profile-assignability

//# A utility type that leaves no member says what '{}' says
type Point = { x: number };
const none: Omit<Point, "x"> = { };
const nothing: Pick<Point, never> = 5;
const never: { [K in never]: number } = "text";
const kind = (value: Omit<Point, "x">): string => typeof value;
console.log(kind(none), kind(nothing), kind(never), kind({ x: 1 } as Point));
//= object number string object

//# level 3 A mapped type over numeric names, or over names that are no identifiers, is an object type with those members
type Level = 1 | 2 | 3;
const names: Readonly<Record<Level, string>> = { 1: "low", 2: "mid", 3: "high" };
const name = (level: Level): string => names[level];
console.log(name(2), Object.entries(names).map(([key, text]) => key + text).join());
enum Side { Left, Right }
const sides: { [S in Side]: string } = { [Side.Left]: "l", [Side.Right]: "r" };
const gone: Partial<Record<200 | 404, string>> = {};
gone[404] = "gone";
const headers: { readonly [H in "content-type" | "x-id"]?: string } = { "x-id": "b" };
console.log(sides[Side.Right], gone, headers["x-id"], headers["content-type"]);
//= mid 1low,2mid,3high
//= r { "404": "gone" } b undefined
