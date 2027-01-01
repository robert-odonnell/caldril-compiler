//# alone A loop taking the first item does not inspect an optional close result
class It { next(): { done: boolean; value: string } { return { done: false, value: "1" }; } return?(): { done: boolean; value: Map<string, number> }; [Symbol.iterator](): It { return this; } } for (const x of new It()) { console.log(x); break; }
//= 1

//# alone empty iteration source, main module can await a fresh empty array
for await (const x of []) {}
await Promise.resolve();

export {};

//# alone for await of, an iterators completion type may be open
class Steps {
    n = 0;
    next(): IteratorResult<number> { return this.n < 3 ? { done: false, value: ++this.n } : { done: true, value: undefined }; }
    return(): IteratorResult<number> { console.log("closed"); return { done: true, value: undefined }; }
}
class Source { [Symbol.iterator]() { return new Steps(); } }
async function* g(): AsyncGenerator<number, void, unknown> { yield* new Source(); }
for await (const n of new Source()) console.log(n);
for await (const n of new Source()) if (n === 2) break;
for await (const n of g()) if (n === 2) break;
//= 1
//= 2
//= 3
//= closed
//= closed

//# alone for await of, an iterators completion type may be open
class Steps {
    n = 0;
    next(): IteratorResult<number, number | undefined> { return this.n < 3 ? { done: false, value: ++this.n } : { done: true, value: 8 }; }
    return(): IteratorResult<number, number | undefined> { console.log("closed"); return { done: true, value: 8 }; }
}
class Source { [Symbol.iterator]() { return new Steps(); } }
async function* g(): AsyncGenerator<number, void, unknown> { yield* new Source(); }
for await (const n of new Source()) console.log(n);
for await (const n of new Source()) if (n === 2) break;
for await (const n of g()) if (n === 2) break;
//= 1
//= 2
//= 3
//= closed
//= closed

//# alone Breaking from for await waits for a synchronous iterator to close.
class Steps {
    next(): IteratorResult<number, unknown> { return { done: false, value: 1 }; }
    return(): IteratorResult<number, unknown> { return { done: true, value: Promise.resolve(1) }; }
}
class Source { [Symbol.iterator]() { return new Steps(); } }
for await (const n of new Source()) { console.log(n); break; }
console.log("closed");
//= 1
//= closed

//# generator, delegated cleanup can throw and outer cleanup runs
function* inner(e: Error): Generator<number, number, unknown> {
    try { yield 1; } finally { if (1 < 2) throw e; }
    return 0;
}
function* outer(e: Error): Generator<number, number, unknown> {
    try { return yield* inner(e); } finally { console.log("cleanup"); }
}
const e = new Error("original");
const it = outer(e);
it.next();
try { it.return(9); } catch (caught) { console.log(caught === e); }
console.log(it.next().done);
//= cleanup
//= true
//= true

//# generator, delegation forwards completions and returns the final value
function* inner(): Generator<number, number, number> {
    try {
        const v = yield 3;
        return v;
    } catch (e) { yield 4; return 5; }
    finally { console.log("inner"); }
}
function* outer(): Generator<number, number, number> {
    try { const v = yield* inner(); return v + 10; }
    finally { console.log("outer"); }
}
const a = outer();
console.log(a.next().value, a.next(2).value);
const b = outer();
b.next();
console.log(b.throw(new Error("x")).value, b.next().value);
const c = outer();
c.next();
console.log(c.return(9).value);
//= inner
//= outer
//= 3 12
//= inner
//= outer
//= 4 15
//= inner
//= outer
//= 9

//# generator, direct calls retain earlier operands
function first(): number { console.log("first"); return 7; }
function sum(a: number, b: number): number { return a + b; }
function* g(): Generator<number, number, number> { return sum(first(), yield 3); }
const i = g();
console.log(i.next().value);
console.log(i.next(8).value);
//= first
//= 3
//= 15

//# level 3 generator, direct consumers step and close the iterator
class Values {
    *numbers(xs: number[]): Generator<number, void, unknown> {
        try { yield* xs; } finally { console.log("closed"); }
    }
    static *text(): Generator<string, void, unknown> { yield* "A😀B"; }
}
const xs = [1];
const v = new Values();
const it = v.numbers(xs);
console.log(it.next().value);
xs.push(2);
console.log(it.next().value);
for (const x of v.numbers(xs)) { console.log(x); break; }
const [a] = v.numbers(xs);
console.log(a);
console.log([...Values.text()].join("-"));
//= 1
//= 2
//= 1
//= closed
//= closed
//= 1
//= A-😀-B

//# generator, functions and methods infer their generator type
class Gen { *items() { yield 1; } static *more() { yield 2; } }
const f = function* () { };
console.log(new Gen().items().next().value, Gen.more().next().value, f().next().done);
//= 1 2 true

//# generator, generator patterns select defaults and drain rest lazily
function* mixed(): Generator<string | number, void, unknown> { yield "a"; yield 2; }
const [s = 0, ...tail] = mixed();
console.log(s, tail.length);
let a: string | number = 0, b: string | number = 0, c: string | number = 0;
[a = 0, b = 0, c = 9] = mixed();
console.log(a, b, c);
//= a 1
//= a 2 9

//# generator, iterable iterator aliases are direct consumers
function* numbers(): Generator<number, number, number> { yield 3; return 4; }
const i: IterableIterator<number, number, number> = numbers();
const alias = i;
console.log(i.next().value, alias.next().value, i.next().done);
//= 3 4 true

//# generator, reentry is a catchable type error
function* run(reenter: () => void): Generator<number, number, number> {
    try { reenter(); } catch (e) { console.log(e instanceof TypeError); }
    yield 4;
    return 5;
}
function again(): void { iterator.next(); }
const iterator = run(again);
console.log(iterator.next().value, iterator.next().value);
//= true
//= 4 5

//# generator, resumed operands and loop bindings keep their values
function* sums(): Generator<number, number, number> {
    let total = 0;
    for (let i = 0; i < 2; i++) {
        total = total + (yield i);
    }
    for (const x of [2, 3]) { yield total + x; }
    return total;
}
const it = sums();
console.log(it.next().value, it.next(5).value, it.next(7).value, it.next().value, it.next().value);
console.log(it.next().value === undefined);
//= 0 1 14 15 12
//= true

//# level 3 generator, structural values and void effects survive iteration
interface Named { name: string; }
class Foo { name = "ok"; }
function* shapes(): Generator<Named, Named, Named> {
    const v = yield new Foo();
    return v;
}
function* foos() { yield new Foo(); }
const xs: Named[] = [...foos()];
console.log(xs[0].name);
const g = shapes();
const a = g.next();
if (!a.done) console.log(a.value.name);
const b = g.next(new Foo());
if (b.value !== undefined) console.log(b.value.name);
function effect(): void { console.log("side"); }
function* effects(): Generator<void, void, unknown> { yield effect(); return effect(); }
const i = effects();
console.log(i.next().done, i.next().done);
//= ok
//= ok
//= ok
//= side
//= side
//= false true

//# generator, suspended for of closes its source on return
function* inner() { try { yield 1; yield 2; } finally { console.log("inner"); } }
function* outer(): Generator<number, number, unknown> {
    for (const n of inner()) { yield n + 10; }
    return 0;
}
const it = outer();
console.log(it.next().value, it.next().value);
console.log(it.return(99).value);
//= 11 12
//= inner
//= 99

//# iterable parameter, a bounded parameter is passed on and takes a cursor
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function join(xs: Iterable<string>): string { return [...xs].join("-"); }
function on<T extends Iterable<string>>(xs: T): string { return join(xs); }
function each<T extends Iterable<string>>(xs: T): string { let s = ""; for (const x of xs) s += x; return s; }
const map = new Map([["k", "v"], ["l", "w"]]);
console.log(on(["a", "b"]), on(new Set(["c"])), on(map.keys()));
console.log(each(map.keys()), each(map.values()), each(["x"].values()), each(new Set(["s"]).keys()));
//= a-b c k-l
//= kl vw x s

//# iterable parameter, a collection takes a source that may be absent
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class Node { }
function iterable(it?: Iterable<string>): number { return new Set(it).size; }
function pairs(it?: Iterable<[string, number]> | null): number { return new Map(it).size; }
function generic<T>(it?: Iterable<T>, xs?: T[] | null): number { return new Set(it).size + new Set(xs).size; }
function builtin(a?: number[], b?: Set<number>, c?: string, d?: Map<string, number>, e?: [string, number][]): number {
    return new Set(a).size + new Set(b).size + new Set(c).size + new Map(d).size + new Map(e).size;
}
function weak(node: Node, it?: Iterable<Node>): boolean { return new WeakSet(it ?? []).has(node); }
const node = new Node();
console.log(iterable(["a"]), iterable(), pairs([["a", 1]]), pairs(null), generic([1], [2]), generic(), generic(undefined, null));
console.log(builtin([1, 2], new Set([1]), "ab", new Map([["a", 1]]), [["a", 1]]), builtin(), weak(node, [node]), weak(node));
//= 1 0 1 0 2 0 0
//= 7 0 true false

//# iterable parameter, a function in a literal returns an object
const a = { of: (p: { n: number }) => ({ twice: p.n * 2 }) };
const b = { of: (p: { s: string }) => ({ size: p.s.length }) };
console.log(a.of({ n: 4 }).twice, b.of({ s: "abc" }).size);
//= 8 3

//# iterable parameter, a function in a literal returns an object
const it = { [Symbol.iterator]() { let i = 0; return { next: () => ({ done: i > 2, value: i++ }) }; } };
for (const v of it) console.log(v);
//= 0
//= 1
//= 2

//# iterable parameter, a literal is made for the iterable beside an array of a class
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class C { n = 1; }
interface N { n: number; }
function total(xs: Iterable<N> | C[]): number { let t = 0; for (const x of xs) t += x.n; return t; }
const mixed: Iterable<N> | C[] = [{ n: 2 }, new C()];
console.log(total([{ n: 2 }]), total([new C()]), total(mixed), total([{ n: 4 }, new C()]));
//= 2 1 3 5

//# iterable parameter, a loop over a union reads its array live and closes its generator
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
function first(it: Iterable<number> | number[]): number { for (const x of it) return x; return -1; }
function grow(it: Iterable<number> | number[], source: number[]): number { let n = 0; for (const x of it) { n += x; if (source.length < 4) source.push(10); } return n; }
const source = [1, 2];
console.log(first(g()), first([8, 9]), grow(source, source));
//= closed
//= 1 8 23

//# level 3 iterable parameter, a parameter constrained to an iterable is iterated
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class Own { *[Symbol.iterator](): Generator<string> { yield "s"; } }
function loop<I extends Iterable<string>>(it: I): string { let s = ""; for (const x of it) s += x; return s; }
function uses<I extends Iterable<string>>(it: I): string { const [first] = it; return [first, [...it].length, new Set(it).size, Array.from(it).length].join(); }
function pairs<I extends Iterable<readonly [string, number]>>(it: I): number { let n = new Map(it).size; for (const [k, v] of it) n += k.length + v; return n; }
function maybe<I extends Iterable<string>>(it?: I): number { return it === undefined ? -1 : [...it].length; }
function two<A extends Iterable<string>, B extends Iterable<number>>(a: A, b: B): number { return [...a].length + new Set(b).size; }
function forward<J extends Iterable<string>>(it: J): string { return loop(it); }
function array<J extends string[]>(it: J): string { return loop(it) + it.length; }
function keep<I extends Iterable<string>>(it: I): I[] { return [it]; }
function hand<I extends Iterable<string>>(it: I, use: (it: I) => number): number { return use(it); }
class Adder { add<I extends Iterable<number>>(it: I): number { let n = 0; for (const x of it) n += x; return n; } }
const arrow = <I extends Iterable<number>>(it: I): number => [...it].length;
const held: Iterable<string> = "xy";
console.log(loop(["a", "b"]), loop(new Set(["c"])), loop("de"), loop(new Own()), loop(held), loop<string[]>(["w"]));
console.log(uses(["a", "a"]), pairs(new Map([["a", 1]])), pairs([["bc", 2]]), maybe(["a"]), maybe(), two("ab", [1, 2, 2]));
console.log(forward(["f"]), forward("gh"), array(["i", "j"]), keep(["k"])[0].length, hand(["l", "m"], xs => xs.length), new Adder().add([1, 2]), arrow(new Set([4])));
//= ab c de s xy w
//= a,2,1,2 3 5 1 -1 4
//= f gh ij2 1 2 3 1

//# iterable parameter, a union held by an iterable is read live
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function twice(xs: Iterable<number>): number { return sum(xs) + sum(xs); }
function hold(xs: Iterable<number> | number[], first: boolean): Iterable<number> { return first ? xs : new Set([5]); }
const items = [1, 2];
const held = hold(items, true);
items.push(3);
console.log(twice(held), twice(hold(items, false)));
//= 12 10

//# iterable parameter, a union of iterables enters an iterable
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function join(xs: Iterable<string>): string { return [...xs].join("-"); }
function given(xs: Iterable<string> | string[]): string { return join(xs); }
function returned(x: string | string[]): Iterable<string> { return x; }
function maybe(x?: string | string[]): string { const xs: Iterable<string> | undefined = x; return xs !== undefined ? join(xs) : "none"; }
function bounded<T extends string | string[]>(x: T): string { const held: { xs: Iterable<string> } = { xs: x }; return join(x) + join(held.xs); }
function generic<T>(xs: Iterable<T> | T[]): number { return count(xs); }
function wider(xs: number[] | Iterable<number>): Iterable<number | string> { return xs; }
console.log(given(["a", "b"]), given(new Set(["c"])), given("de"), join(returned("fg")), join(returned(["h"])));
console.log(maybe("ij"), maybe(["k"]), maybe(), bounded("lm"), generic([1, 2]), generic(new Set(["n"])));
console.log([...wider([1, 2])].join(), [...wider(new Set([3]))].join());
//= a-b c d-e f-g h
//= i-j k none l-ml-m 2 1
//= 1,2 3

//# iterable parameter, a union's object whose items the slot stores another way converts each
class Upto {
  constructor(readonly n: number) {}
  [Symbol.iterator](): Iterator<number> {
    let at = 0;
    const n = this.n;
    return {
      next(): IteratorResult<number> { return at < n ? { done: false, value: ++at } : { done: true, value: undefined }; },
      return(): IteratorResult<number> { console.log("closed"); return { done: true, value: undefined }; },
    };
  }
}
function wider(xs: number[] | Iterable<number>): Iterable<number | string> { return xs; }
function own(xs: Upto | string[]): string { let all = ""; for (const x of xs) all += x; return all; }
function* through(): Generator<number | string> { yield* wider(new Upto(3)); }
console.log([...wider(new Upto(2))].join(), [...wider([4])].join(), own(new Upto(2)), own(["a"]));
for (const x of wider(new Upto(3))) if (x === 2) break;
const steps = through();
console.log(steps.next().value);
try { steps.throw(new Error("stop")); } catch (e) { console.log(e instanceof TypeError); }
//= 1,2 4 12 a
//= closed
//= 1
//= closed
//= true

//# iterable parameter, a loop over iterables of an array of a union makes each item an iterable
const rows: (number[] | Iterable<number>)[] = [new Set([1, 2]), [5]];
const same: Iterable<Iterable<number>> = rows;
const wide: Iterable<Iterable<number | string>> = rows;
for (const row of same) console.log([...row].join());
for (const row of wide) console.log([...row].join());
//= 1,2
//= 5
//= 1,2
//= 5

//# iterable parameter, a literal beside an array of iterables, and a Set of iterables, hold each item as one
type Row = Iterable<number>;
const all = (rows: Iterable<Row>): string => { let text = ""; for (const row of rows) text += [...row].join() + ";"; return text; };
const rows: Row[] | Iterable<Row> = [[1, 2], [3]];
let sum = 0;
for (const row of rows) for (const x of row) sum += x;
console.log(sum, all(rows));
const fixed: readonly Row[] | Iterable<Row> = [new Set([4]), [5]];
console.log(all(fixed));
const mixed = new Set<number[] | Row>([[1, 2], new Set([3])]);
for (const row of mixed) console.log([...row].join());
console.log(all(mixed), all(new Set<Row>([[6]])), all(new Map<string, number[] | Row>([["a", [7]], ["b", new Set([8])]]).values()));
//= 6 1,2;3;
//= 4;5;
//= 1,2
//= 3
//= 1,2;3; 6; 7;8;

//# alone A spread keeps each row iterable
const rows: number[][] = [[1]];
console.log(new Set<Iterable<number>>([...rows.map((row): Iterable<number> => row)]).size);
console.log(new Set<Iterable<number>>([...rows]).size);
//= 1
//= 1

//# iterable parameter, an array or an iterable from ?? has a declared type
function either(a: number[] | undefined, b: Iterable<number>): string {
    const declared: Iterable<number> = a ?? b;
    return [...declared].join() + count(a ?? b);
}
function count(items: readonly number[] | Iterable<number>): number { let n = 0; for (const _ of items) n++; return n; }
console.log(either([1, 2], []), either(undefined, new Set([3])));
//= 1,22 31

//# alone A writable narrowed array cannot hide a wider iterator
function f(a: number[] | undefined, b: Iterable<number>): void {
    console.log([...a ?? b].length);
    const narrowed: number[] | Iterable<number> = a ?? b;
    console.log([...narrowed].length);
}
f([1], []);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Iterable<number>' and the destination is 'number[] | Iterable<number>'. Write through the original type or make a separate copy.

//# iterable parameter, an array beside an iterable in ??
function given(xs?: Iterable<number>): Iterable<number> | undefined { return xs; }
const items: Iterable<number> = given() ?? [];
console.log([...items].length, [...given() ?? []].length, [...given([1]) ?? []].length);
//= 0 0 1

//# level 3 alone iterable parameter, a union of sources is iterated
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class Own { *[Symbol.iterator](): Generator<number> { yield 7; } }
interface Named { name: string; }
class Cat { name = "cat"; lives = 9; }
function loop(it: Iterable<string> | string[]): string { let s = ""; for (const x of it) s += x; return s; }
function uses(it: Iterable<string> | string[]): string {
    const [first] = it;
    let next: string | undefined; let rest: string[];
    [next, ...rest] = it;
    return [first, next, rest.length, [...it, "z"].join(""), new Set(it).size, Array.from(it).length, Array.from(it, x => x + "!").join("")].join();
}
function* passOn(it: Iterable<string> | string[]): Generator<string> { for (const x of it) yield x; yield* it; }
async function later(it: Iterable<string> | string[]): Promise<string> { let s = ""; for (const x of it) { await Promise.resolve(); s += x; } return s; }
function text(it: string | string[]): string { return [...it].join("-") + new Set(it).size + Array.from(it).length; }
function arrays(it: string[] | number[]): string { let s = ""; for (const x of it) s += x; return s; }
function bytes(it: Uint8Array | number[]): number { return Math.max(...it) + new Uint8Array(it).length; }
function own(it: Own | number[]): number { let n = 0; for (const x of it) n += x; return n; }
function names(it: Iterable<Named> | Cat[]): string { let s = ""; for (const x of it) s += x.name; return s; }
function generic<T>(it: Iterable<T> | T[]): T[] { const out: T[] = []; for (const x of it) out.push(x); return [...out, ...it, ...new Set(it)]; }
function maybe(it?: Iterable<string> | string[]): number { return new Set(it).size; }
console.log(loop(["a", "b"]), loop(new Set(["c"])), loop("de"), uses(["a", "b"]), uses("cd"));
console.log([...passOn(["a"]), ...passOn("b")].join(), text("aé😀"), text(["ab", "ab"]), arrays([1, 2]), arrays(["x"]));
console.log(bytes([1, 5]), bytes(new Uint8Array([4])), own([1, 2]), own(new Own()), names([new Cat()]), names(new Set([new Cat()])));
console.log(generic([1, 1]).join(), generic("ab").join(), maybe(["a", "a"]), maybe());
void later(["p", "q"]).then(s => { console.log(s); });
//= ab c de a,a,1,abz,2,2,a!b! c,c,1,cdz,2,2,c!d!
//= a,a,b,b a-é-😀33 ab-ab12 12 x
//= 7 5 3 7 cat cat
//= 1,1,1,1,1 a,b,a,b,a,b 1 0
//= pq

//# iterable parameter, an array is read by index through the parameter
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
const a = new Array<number>(3000).fill(1); console.log(sum(a));
//= 3000

//# iterable parameter, an array saved over a suspension enters the parameter once
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function add(xs: Iterable<number>, more: number): number { return sum(xs) + more; }
function* ask(): Generator<number, void, number> { console.log(add([1, 2], yield 1)); }
const asked = ask();
asked.next();
asked.next(5);
//= 8

//# iterable parameter, an assertion enters an iterable
const m = new Map([["a", 1]]);
const it = m as Iterable<[string, number]>;
m.set("b", 2);
for (const [k, v] of it) console.log(k + v);
console.log([...(m as Iterable<[string, number]>)].length, new Map(<Iterable<[string, number]>>m).get("b"));
//= a1
//= b2
//= 2 2

//# iterable parameter, an assertion to an iterable holds its source
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class Own { *[Symbol.iterator](): Generator<number> { yield 9; } }
const set = new Set([1]) as Iterable<number>;
const map = new Map([["a", 1]]) as Iterable<[string, number]>;
const wider = <Iterable<number | string>>new Set([2]);
function maybe(x?: Set<number>): number { const it = x as Iterable<number> | undefined; return it === undefined ? -1 : [...it].length; }
console.log([...set].join(), [...map].length, [...wider].join(), sum([1, 2] as Iterable<number>), count("ab" as Iterable<string>), maybe(new Set([1])), maybe());
for (const x of new Own() as Iterable<number>) console.log(x);
//= 1 1 2 3 2 1 -1
//= 9

//# iterable parameter, another projects class with an iterable is extended
import { Bag } from "Sums/sums.ts";
class Mine extends Bag { override name(): string { return "mine"; } }
class More extends Mine { override each(m: Iterable<number>): Iterable<number> { return super.each(this.xs); } }
const show = (b: Bag): string => { let s = b.name(); for (const x of b.each(new Set([1, 2]))) s += ` ${x}`; return `${s} ${b.sum()}`; };
console.log(show(new Mine([7])));
console.log(show(new More([8, 9])));
//@ Sums/sums.ts
export abstract class Bag {
    private readonly own: Iterable<number> = [100];
    constructor(protected readonly xs: Iterable<number>) {}
    abstract name(): string;
    each(more: Iterable<number>): Iterable<number> { return more; }
    sum(): number { let n = 0; for (const x of this.each([5])) n += x; for (const x of this.own) n += x; return n; }
}
//= mine 1 2 105
//= mine 8 9 117

//# iterable parameter, another projects parameter takes a source
import { sum, Bag } from "Sums/sums.ts";
function* g(): Generator<number> { yield 5; yield 6; }
const bag = new Bag().add([1, 2]).add(new Set([3])).add(g());
let n = 0;
for (const x of bag.each()) n += x;
console.log(sum([1, 2]), sum(g()), n, sum(bag.each()));
//@ Sums/sums.ts
export function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
export class Bag { readonly held: number[] = []; add(xs: Iterable<number>): this { for (const x of xs) this.held.push(x); return this; } each(): Iterable<number> { return this.held; } }
//= 3 11 17 17

//# level 3 iterable parameter, array from closes the source when its mapper throws
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class Upto {
    constructor(readonly n: number) {}
    *[Symbol.iterator](): Generator<number> {
        try { for (let i = 1; i <= this.n; i++) { console.log("give", i); yield i; } } finally { console.log("closed"); }
    }
}
function doubled(xs: Iterable<number>, bad: number): number[] {
    return Array.from(xs, x => { console.log("map", x); if (x === bad) throw new Error("stop"); return x * 2; });
}
console.log(doubled(new Upto(2), 0).join());
try { doubled(new Upto(2), 1); } catch (e) { console.log((e as Error).message); }
console.log(Array.from(new Upto(1)).join());
const sized = { length: 1, *[Symbol.iterator]() { yield 3; yield 4; } };
console.log(Array.from(sized, (x, i) => x * 10 + i).join());
//= give 1
//= map 1
//= give 2
//= map 2
//= closed
//= 2,4
//= give 1
//= map 1
//= closed
//= stop
//= give 1
//= closed
//= 1
//= 30,41

//# iterable parameter, array from takes the parameter
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function list(xs: Iterable<string>): string[] { return Array.from(xs); }
function marked(xs: Iterable<string>): string[] { return Array.from(xs, (x, i) => x + i); }
function each<T, U>(xs: Iterable<T>, map: (x: T, i: number) => U): U[] { return Array.from(xs, map); }
class Bag<T> { readonly items: T[]; constructor(xs: Iterable<T>) { this.items = Array.from(xs); } }
function* words(): Generator<string> { yield "p"; yield "q"; }
console.log(list(["a", "b"]).join(), list("xy").join(), list(new Set(["s"])).join(), list(new Map([["k", 1]]).keys()).join(), list(words()).join(), list([]).length);
console.log(marked(["a", "b"]).join(), marked("xy").join(), marked(words()).join(), each([1, 2], x => x + 1).join(), new Bag(new Set([3, 4])).items.join());
const source = ["a"];
const copy = list(source);
copy.push("b");
console.log(source.length, copy.length, new Set(list("aab")).size, each(new Map([["k", 1]]), ([k, v]) => k + v).join());
//= a,b x,y s k p,q 0
//= a0,b1 x0,y1 p0,q1 2,3 3,4
//= 1 2 2 k1

//# iterable parameter, collections and spreads take an iterable in generic code
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function set<T>(it: Iterable<T>): Set<T> { return new Set(it); }
function map<K, V>(it: Iterable<[K, V]>): Map<K, V> { return new Map(it); }
function spread<T>(it: Iterable<T>, last: T): T[] { return [...it, last]; }
class Bag<T> {
    readonly items: T[]; readonly seen: Set<T>;
    constructor(it: Iterable<T>) { this.items = Array.from(it); this.seen = new Set(it); }
    index<K>(key: (item: T) => K): Map<K, T> { return new Map(Array.from(this.items, x => [key(x), x])); }
}
const bag = new Bag(["a", "bb", "a"]);
console.log(set([1, 1, 2]).size, set("aab").has("b"), map([["a", 1], ["b", 2]]).get("b"), map(new Map([[1, "x"]])).get(1));
console.log(spread(new Set([1]), 2).join(), bag.items.length, bag.seen.size, bag.index(x => x.length).get(2));
//= 2 true 2 x
//= 1,2 3 2 bb

//# iterable parameter, defaults and absent values
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function fallback(xs: Iterable<number> = [1, 2]): number { return sum(xs) + sum(xs); }
function optional(xs?: Iterable<number>): number { return xs === undefined ? -1 : sum(xs); }
function forward(xs?: number[]): number { return optional(xs); }
console.log(fallback(), fallback([5]), fallback(new Set([7])), optional(), optional([3]), forward(), forward([4]));
//= 6 10 14 -1 3 -1 4

//# iterable parameter, every builtin source enters a generic and a closed parameter
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function* g(): Generator<number> { yield 1; yield 2; }
const map = new Map([["a", 1], ["b", 2]]);
console.log(count([1, 2, 3]), count(new Set([1, 2])), count(map), count(map.keys()), count("aé😀"), count(g()));
console.log(sum([1, 2, 3]), sum(new Set([1, 2])), sum(map.values()), sum(g()), sum(new Uint8Array([4, 5])));
console.log(count(map.entries()), count([7, 8].entries()), count([7, 8].keys()), count([]), sum([]));
//= 3 2 2 2 3 2
//= 6 3 3 3 9
//= 2 2 2 0 0

//# iterable parameter, every slot of the type takes a source
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class Box { items: Iterable<number>; constructor(xs: Iterable<number>) { this.items = xs; } }
const box = new Box([1, 2]);
box.items = new Set([5]);
const arrow = (): Iterable<number> => new Set([1]);
const field: { xs: Iterable<number> } = { xs: [1, 2, 3] };
let v: Iterable<string> = "abc";
const before = count(v);
v = ["x"];
function choose(b: boolean): number { return sum(b ? [1, 2] : new Set([5])); }
function other(xs?: number[]): number { return sum(xs ?? new Set([8])); }
function rest(...xs: Iterable<number>[]): number { let n = 0; for (const x of xs) n += sum(x); return n; }
function either(x: Iterable<number> | number): number { return typeof x === "number" ? x : sum(x); }
console.log(sum(box.items), sum(arrow()), sum(field.xs), before, count(v));
console.log(choose(true), choose(false), other(), other([3]), rest([1], new Set([2])), either(1), either([1, 2]));
//= 5 1 6 3 1
//= 3 5 8 3 3 1 3

//# iterable parameter, generic code passes its own containers on
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function array<T>(xs: T[]): number { return count(xs); }
function set<T>(xs: Set<T>): number { return count(xs); }
class Bag<T> {
    private readonly items: T[] = [];
    addAll(xs: Iterable<T>): this { for (const x of xs) this.items.push(x); return this; }
    each(): Iterable<T> { return this.items; }
}
const bag = new Bag<string>().addAll(["a", "b"]).addAll("xyz").addAll(new Map([["m", 1]]).keys());
console.log(array([1, 2]), array(["a"]), set(new Set(["a"])), [...bag.each()].join(""));
//= 2 1 1 abxyzm

//# iterable parameter, items are converted to the declared item
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
interface Named { readonly name: string }
class Dog { constructor(readonly name: string, readonly age: number) {} }
class Cat { readonly name = "c"; }
function names(xs: Iterable<Named>): string { let r = ""; for (const x of xs) r += x.name; return r; }
function show(xs: Iterable<number | string>): string { let r = ""; for (const x of xs) r += typeof x + x; return r; }
function flat(xss: Iterable<Iterable<number>>): number { let n = 0; for (const xs of xss) n += sum(xs); return n; }
function* dogs(): Generator<Dog> { yield new Dog("g", 3); }
const ds = [new Dog("a", 1), new Dog("b", 2)];
const nested = [[1, 2], [3]];
console.log(names(ds), names(new Set(ds)), names(dogs()), names([...ds, new Cat(), { name: "z" }]));
console.log(show([1]), show(new Set(["a"])), show([1, "b"]), flat(nested), flat([[4], [5]]), flat([new Set([1])]));
//= ab ab g abcz
//= number1 stringa number1stringb 6 9 1

//# level 3 iterable parameter, its source is read live
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
const a = [1, 2];
function grow(xs: Iterable<number>): number { let n = 0; for (const x of xs) { n += x; if (a.length < 4) a.push(10); } return n; }
const s = new Set([1, 2, 3]);
function change(xs: Iterable<number>): string { let r = ""; for (const x of xs) { r += x; s.delete(2); if (x < 3) s.add(9); } return r; }
function manual(xs: Iterable<number>): string {
    const it = xs[Symbol.iterator]();
    let r = "";
    for (let step = it.next(); step.done !== true; step = it.next()) r += step.value;
    r += it.next().done;
    a.push(4);
    return r + it.next().done;
}
console.log(grow(a), change(s));
a.length = 2;
console.log(manual(a));
//= 23 139
//= 12truetrue

//# iterable parameter, leaving a loop early and iterating again
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
function twice(xs: Iterable<number>): void {
    let text = "";
    for (const x of xs) { text += x; break; }
    for (const x of xs) text += "," + x;
    console.log(text);
}
function fail(xs: Iterable<number>): void { for (const x of xs) throw new Error("e" + x); }
twice([1, 2]); twice(new Set([1, 2])); twice(new Set([1, 2]).values()); twice(g());
try { fail(g()); } catch (e) { if (e instanceof Error) console.log(e.message); }
try { fail([5]); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= 1,1,2
//= 1,1,2
//= 1,2
//= closed
//= 1
//= closed
//= e1
//= e5

//# level 3 alone iterable parameter, other consumers of the parameter
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function array<T>(xs: Iterable<T>): T[] { return [...xs]; }
function pick(xs: Iterable<number>): number { const [p, q = 5, ...r] = xs; return (p ?? 0) * 100 + q * 10 + r.length; }
function* all(xs: Iterable<number>): Generator<number> { yield* xs; for (const x of xs) yield x * 10; }
function pairs(xs: Iterable<[string, number]>): number { let n = 0; for (const [k, v] of xs) n += v + k.length; return n + new Map(xs).size; }
async function later(xs: Iterable<number>): Promise<number> { let n = 0; for (const x of xs) { await Promise.resolve(0); n += x; } return n; }
console.log(array([1, 2]).length, array("ab")[1], array(new Map([["k", 1]]))[0]![0], new Set(array([1, 1])).size);
console.log(pick([1]), pick(new Set([1, 2, 3, 4])), sum(all([1, 2])), pairs(new Map([["a", 1]])), pairs([["bb", 2]]));
await later(new Set([4, 5])).then(n => console.log(n));
//= 2 b k 1
//= 150 122 33 3 5
//= 9

//# level 3 iterable parameter, other forms of the language take a source
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
function tag(s: TemplateStringsArray, xs: Iterable<number>): number { return s.length * 10 + sum(xs); }
function text(xs: Iterable<string>): string { let r = ""; for (const x of xs) r += x + ";"; return r; }
class Late { xs!: Iterable<number>; add(xs: Iterable<number>, by = 1): number { return sum(xs) + by; } }
const late = new Late();
late.xs = new Set([4]);
const add = late.add;
const m = "ab".match(/(a)(b)/)!;
console.log(tag`a${[1, 2]}b`, tag`${new Map([[5, 1]]).keys()}`, text(m), sum(late.xs), add([1, 2]), add(new Set([3]), 5));
function given(xs?: Iterable<number> | null): boolean { return xs == null; }
console.log(given(), given(null), given([]));
//= 23 25 ab;a;b; 4 4 8
//= true true false

//# iterable parameter, user iterables in generic consumers
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
class Upto {
    constructor(readonly n: number) {}
    [Symbol.iterator](): Iterator<number> {
        let i = 0; const n = this.n;
        return { next(): IteratorResult<number> { return i < n ? { done: false, value: i++ } : { done: true, value: undefined }; } };
    }
}
class Tree { constructor(readonly xs: number[]) {} *[Symbol.iterator](): Generator<number> { for (const x of this.xs) yield x; } }
const tree = new Tree([1, 2, 3]);
console.log(sum(new Upto(4)), count(new Upto(3)), sum(tree), sum(tree), count(tree));
//= 6 3 6 6 3

//# level 3 iterable parameter, what the made object answers is admitted
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
const list: Iterable<number>[] = [];
const one: Iterable<number> = [1, 2];
list.push(one);
function has(x?: Iterable<number>): boolean { return x ? true : false; }
function kind(x: Iterable<number> | number): string { return typeof x; }
console.log(list.includes(one), sum(list[0]!), has(), has([]), kind([1]), kind(4));
//= true 3 false true object number

//# a yield in a branch of ?:
function* g(x: boolean): Generator<number, number, number> { return x ? yield 1 : 2; }
const i = g(true);
console.log(i.next().value, i.next(5).value, g(false).next().value);
//= 1 5 2

//# a yield on the right of &&= is reached only where it assigns
function* g(on: boolean): Generator<string, boolean, boolean> {
    const w = on &&= yield "y";
    console.log(w);
    return on;
}
console.log(g(false).next().done);
const i = g(true);
console.log(i.next().value);
console.log(i.next(false).value);
//= false
//= true
//= y
//= false
//= false

//# alone a shared property can change across a yield in &&=
const o = { on: false }; function* g(): Generator<string, void, boolean> { const w = o.on &&= yield "y"; console.log(w); }
console.log(g().next().done);
o.on = true;
const i = g();
console.log(i.next().value);
i.next(false);
console.log(o.on);
//! Relying on a previous type check across a possible change is not in Caldril at level 4. Check the value again after the call.

//# a yield in a branch of a using declaration's value
function* g(flag: boolean): Generator<number, void, null> {
    using a = null, b = flag ? yield 1 : null;
    console.log(a, b);
}
const i = g(true);
console.log(i.next().value, i.next(null).done, g(false).next().done);
//= null null
//= null null
//= 1 true true

//# A generator viewed at a wider item type
function* g(): Generator<number, void, unknown> { yield 1; }
const h: Generator<number | string, void, unknown> = g();
console.log(h.next().value);
//= 1

//# alone A generator may yield from finally
function* g(): Generator<number> { try { yield 1; } finally { yield 2; } }
console.log([...g()].join());
//= 1,2

//# alone An iterator result cannot be changed in place
function* g(): Generator<number, void, unknown> { yield 1; } const r = g().next(); r.done = true;
//! union-write
//! generator-result-write

//# level 3 generator, queued tasks and abandoned generators do not run during resume
async function queued(): Promise<void> { await Promise.resolve(); console.log("queued"); }
function* values(): Generator<number, number, number> {
    try {
        const n = yield 1;
        yield n;
        return 3;
    } finally { console.log("cleanup"); }
}
void queued();
const abandoned = values();
abandoned.next();
const unopened = values();
console.log(unopened.return(9).value);
const it = values();
console.log(it.next(8).value, it.next(6).value, it.return(2).value, it.next().done);
console.log(it.return(7).value);
//= 9
//= cleanup
//= 1 6 2 true
//= 7
//= queued

//# Calling a synchronous generator function or method creates a generator and leaves its body suspended.
function* numbers(): Generator<number, void, unknown> { console.log("enter function"); yield 1; }
class Source { *numbers(): Generator<number, void, unknown> { console.log("enter method"); yield 2; } }
const a = numbers();
const b = new Source().numbers();
console.log("created");
for (const x of a) console.log(x);
for (const x of b) console.log(x);
//= created
//= enter function
//= 1
//= enter method
//= 2

//# level 3 The profile library's `Generator` and `IterableIterator` views support direct `next`, `return` and `throw` calls.
function* numbers(): Generator<number, number, unknown> { yield 1; return 0; }
const a: Generator<number, number, unknown> = numbers();
console.log(a.next().value, a.return(5).value, a.next().done);
const b: IterableIterator<number, number, unknown> = numbers();
console.log(b.next().value, b.return!(6).value, b.next().done);
const c: IterableIterator<number, number, unknown> = numbers();
try { c.throw!(new Error("stop")); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= 1 5 true
//= 1 6 true
//= stop

//# alone A generator rethrows a primitive sent before its first resume
function* numbers(): Generator<number, void, unknown> { yield 1; }
try { numbers().throw(3); } catch (e) { console.log(e === 3); }
//= true

//# A generator given as one of a wider item type
function* numbers(): Generator<number, void, unknown> { yield 1; }
const wide: Generator<number | string, void, unknown> = numbers();
console.log(wide.next().value);
//= 1

//# accepted forms, a method that only throws supplies any result
interface I { m(): number; }
const o: I = { m() { throw new Error("not implemented"); } };
try { o.m(); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= not implemented

//# generator, each next runs only to the next yield
function* steps(n: number): Generator<number, number, number> {
    console.log("enter");
    let v = n + 1;
    yield v;
    v = v + 1;
    yield v;
    return 99;
}
const abandoned = steps(50);
const g = steps(6);
console.log("start");
console.log(g.next(100).value);
console.log(g.next().value);
console.log(g.next().value);
console.log(g.next().done);
//= start
//= enter
//= 7
//= 8
//= 99
//= true

//# iterable parameter, a cursors next may be a property
function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
interface Step { done: boolean; value: number; }
interface Cursor { next: () => Step; return?: () => Step; }
class Range {
    constructor(private readonly end: number) {}
    [Symbol.iterator](): Cursor {
        let i = 0;
        return { next: () => ({ done: i >= this.end, value: i++ }), return: () => { console.log("closed"); return { done: true, value: 0 }; } };
    }
}
class Down { n = 2; next = (): Step => ({ done: this.n === 0, value: this.n-- }); [Symbol.iterator](): Down { return this; } }
console.log([...new Range(3)].join(), [...new Down()].join());
for (const x of new Range(3)) { console.log(x); break; }
//= 0,1,2 2,1
//= 0
//= closed

//# level 3 The profile library’s `AsyncGenerator` and `AsyncIterableIterator` views support direct `next`, `return` and `throw` calls.
async function* numbers(): AsyncGenerator<number, number, unknown> { yield 1; return 0; }
const a: AsyncGenerator<number, number, unknown> = numbers();
console.log((await a.next()).value, (await a.return(5)).value);
const b: AsyncIterableIterator<number, number, unknown> = numbers();
console.log((await b.next()).value, (await b.return!(6)).value);
const c: AsyncIterableIterator<number, number, unknown> = numbers();
try { await c.throw!(new Error("stop")); } catch (e) { if (e instanceof Error) console.log(e.message); }
//= 1 5
//= 1 6
//= stop

//# The generator’s `[Symbol.asyncIterator]()` returns the same object.
async function* numbers(): AsyncGenerator<number, void, unknown> { yield 1; }
const it = numbers();
console.log(it[Symbol.asyncIterator]() === it);
//= true

//# level 3 the unobserved-fault rule applies
async function* numbers(): AsyncGenerator<number, void, unknown> { throw new Error("bad"); }
void numbers().next();
//^ trap Caldril.TypeScript.Runtime.Error: bad

//# alone A readonly value remains available through an erased generic base
class B<T> { constructor(readonly x: T) {} }
class D<T> extends B<T> {}
const d: D<string> = new D("a");
const b: B<unknown> = d;
console.log(b.x);
//= a

//# a generator function with type parameters, and a method of a generic class that is a generator
function* pairs<T>(xs: readonly T[]): Generator<[number, T], number, unknown> {
    let i = 0;
    for (const x of xs) yield [i++, x];
    return i;
}
class Tree<T> {
    constructor(readonly value: T, readonly left: Tree<T> | null = null, readonly right: Tree<T> | null = null) {}
    *walk(): Generator<T, void, unknown> {
        if (this.left) yield* this.left.walk();
        yield this.value;
        if (this.right) yield* this.right.walk();
    }
    static *of<U>(...values: U[]): Generator<Tree<U>> { for (const value of values) yield new Tree(value); }
}
for (const [i, x] of pairs(["a", "b"])) console.log(i, x.length);
console.log([...new Tree(2, new Tree(1), new Tree(3)).walk()].join(), [...new Tree("b", new Tree("a")).walk()].join());
console.log([...Tree.of(true, false)].map(tree => tree.value).join());
function outer<T>(x: T): T[] {
    function* twice(): Generator<T> { yield x; yield x; }
    return [...twice()];
}
console.log(outer(4).join(), outer("s").join());
//= 0 1
//= 1 1
//= 1,2,3 a,b
//= true,false
//= 4,4 s,s

//# what a generic generator is sent, returns and catches; its cleanup and what its closures hold
function* echo<T>(first: T): Generator<T, string, T> {
    let last = first;
    try { while (true) last = yield last; } catch (e) { return e instanceof Error ? e.message : ""; } finally { console.log("end"); }
}
const it = echo(1);
console.log(it.next().value, it.next(5).value, it.throw(new Error("stop")).value);
const text = echo("a");
text.next();
console.log(text.return("bye").value);
function* readers<T>(xs: T[]): Generator<() => T, void, unknown> { for (const x of xs) yield () => x; }
console.log([...readers(["a", "b"])].map(read => read()).join());
class Resource<T> { constructor(readonly name: T) {} [Symbol.dispose](): void { console.log("dispose", typeof this.name); } }
function* held<T>(x: T): Generator<T, void, unknown> { using r = new Resource(x); yield r.name; }
for (const x of held(7)) console.log(x);
//= end
//= 1 5 stop
//= end
//= bye
//= a,b
//= 7
//= dispose number

//# level 3 alone an async generator function with type parameters, and an async generator method of a generic class
async function* map<T, U>(xs: AsyncIterable<T>, f: (x: T) => U | Promise<U>): AsyncGenerator<U, void, unknown> { for await (const x of xs) yield await f(x); }
async function* all<T>(xs: (T | Promise<T>)[]): AsyncGenerator<T, void, unknown> { for (const x of xs) yield x; }
class Queue<T> {
    constructor(private items: T[]) {}
    async *drain(): AsyncGenerator<T, number, unknown> { let n = 0; while (this.items.length > 0) { yield this.items.shift()!; n++; } return n; }
}
for await (const s of map(all([1, Promise.resolve(2)]), async n => "v" + n)) console.log(s);
const drained = new Queue(["q"]).drain();
console.log((await drained.next()).value, (await drained.next()).value);
//= v1
//= v2
//= q 1

//# An async generator awaits a yielded promise.
async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
for await (const x of one(Promise.resolve(1))) console.log(typeof x);
//= number

//# alone An async generator resolves an item sent through a generic argument
async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
async function count<U>(x: U): Promise<number> { let n = 0; for await (const _ of one(x)) n++; return n; }
console.log(await count(3));
console.log(await count(Promise.resolve(3)));
//= 1
//= 1

//# alone an object that hides a 'then' traps where a generic async generator gives it
class A { then(): void {} }
async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
const hidden: unknown = new A();
for await (const v of one(hidden)) console.log(v === hidden);
//^ trap TypeMismatch: main.ts:2:66: A promise is given an object whose type does not show that it has a 'then' method.

//# alone an implicit await of a promise that may be absent, in a generic class
class G<T> { async *g(x: Promise<T> | null) { yield x; } }
for await (const v of new G<number>().g(Promise.resolve(3))) console.log(v);
for await (const v of new G<string>().g(null)) console.log(v);
//= 3
//= null

//# alone A rethrow resumes its original catch after yield
function* g(): Generator<number> { try { throw new Error("x"); } catch (e) { yield 1; throw e; } }
try { for (const n of g()) console.log(n); } catch (e) { console.log("caught"); }
//= 1
//= caught

//# alone for await of, async hook wins and exhaustion does not close
class Cursor {
    i = 0;
    async next() { this.i++; return {done: this.i > 2, value: this.i}; }
    async return() { console.log("closing"); return {done: true, value: 0}; }
}
class Both {
    [Symbol.iterator]() { console.log("wrong hook"); return {next() { return {done: false, value: 0}; }}; }
    [Symbol.asyncIterator]() { console.log("open"); return new Cursor(); }
}
function source(): Both { console.log("source"); return new Both(); }
class Work {
    async run(): Promise<void> { for await (const n of source()) console.log(n); }
}
const run = async (): Promise<void> => { await new Work().run(); };
await run();
//= source
//= open
//= 1
//= 2

//# alone `yield*` selects the represented `Symbol.asyncIterator` hook first and otherwise uses synchronous iteration.
class Both {
    *[Symbol.iterator](): Generator<number, void, unknown> { yield 1; }
    async *[Symbol.asyncIterator](): AsyncGenerator<number, void, unknown> { yield 2; }
}
async function* all(): AsyncGenerator<number, void, unknown> { yield* new Both(); yield* [3]; }
for await (const x of all()) console.log(x);
//= 2
//= 3

//# alone It awaits an async cursor’s step and uses the result’s value directly.
class Cursor { n = 0; async next(): Promise<IteratorResult<number, undefined>> { return this.n < 2 ? { done: false, value: ++this.n } : { done: true, value: undefined }; } }
class Source { [Symbol.asyncIterator](): Cursor { return new Cursor(); } }
async function* all(): AsyncGenerator<number, void, unknown> { yield* new Source(); }
for await (const x of all()) console.log(x);
//= 1
//= 2

//# level 3 alone Async yield* uses the async hook through a synchronous view.
class Both {
    *[Symbol.iterator](): Generator<number, void, unknown> { console.log("sync hook"); yield 1; }
    async *[Symbol.asyncIterator](): AsyncGenerator<number, void, unknown> { yield 2; }
}
interface OnlySync { [Symbol.iterator](): Generator<number, void, unknown>; }
async function* all(source: OnlySync): AsyncGenerator<number, void, unknown> { yield* source; }
console.log((await all(new Both()).next()).value);
//= 2

//# 'for await' loops are only allowed within async functions and at the top levels of modules
function f() { for await (const n of [1]) console.log(n); }
//! TS1103

//# alone An async rethrow resumes its catch after an awaited loop yields
async function* f() { try { throw new Error(); } catch (e) { for await (const x of [1]) yield x; throw e; } }
try { for await (const n of f()) console.log(n); } catch (e) { if (e instanceof Error) console.log("caught"); }
//= 1
//= caught

//# alone for await of, abrupt completions await close and preserve precedence
class Cursor {
    index = 0;
    constructor(readonly fail: boolean) {}
    async next() { return {done: false, value: ++this.index}; }
    async return() {
        const marker = await later();
        console.log(marker, this.index);
        if (this.fail) throw new Error("close");
        return {done: true, value: 0};
    }
}
async function later(): Promise<string> { return "closed"; }
class Data {
    constructor(readonly bad: boolean) {}
    [Symbol.asyncIterator]() { return new Cursor(this.bad); }
}
async function returning(): Promise<number> {
    for await (const n of new Data(false)) return n;
    return 0;
}
outer: for (const j of [0, 1]) {
    inner: for await (const n of new Data(false)) {
        if (n === 1) continue inner;
        if (j === 0) continue outer;
        break;
    }
}
console.log("return", await returning());
try { for await (const n of new Data(true)) break; }
catch (e) { if (e instanceof Error) console.log(e.message); }
const body = new Error("body");
try { for await (const n of new Data(true)) throw body; }
catch (e) { console.log("same", e === body); }
//= closed 2
//= closed 2
//= closed 1
//= return 1
//= closed 1
//= close
//= closed 1
//= same true

//# alone for await of, async step leaves its task valued element unchanged
let resolve: (n: number) => void = n => {};
const pending = new Promise<number>(r => { resolve = n => r(n); });
class Reply {
    readonly done = false;
    constructor(readonly value: Promise<number>) {}
}
class Cursor {
    async next(): Promise<Reply> { return new Reply(pending); }
}
class Data { [Symbol.asyncIterator]() { return new Cursor(); } }
for await (const task of new Data()) {
    console.log("body");
    resolve(5);
    console.log(await task);
    break;
}
//= body
//= 5

//# alone for await of, failing close keeps the original raise site
function raiseFromBody(): void { throw new Error("body fault"); }
async function* source(): AsyncGenerator<number, void, void> {
    try { yield 1; }
    finally { console.log("closed"); throw new Error("close fault"); }
}
async function* middle(): AsyncGenerator<number, void, void> {
    for await (const n of source()) { yield n; raiseFromBody(); }
}
const it = middle();
console.log((await it.next()).value);
await it.next();
//^ trap Caldril.TypeScript.Runtime.Error: body fault

//# level 3 alone For await uses the async hook even through a synchronous view.
class SyncCursor { next() { return {done: false, value: 1}; } }
interface SyncOnly { [Symbol.iterator](): SyncCursor; }
class Both {
    [Symbol.iterator](): SyncCursor { console.log("wrong hook"); return new SyncCursor(); }
    async *[Symbol.asyncIterator](): AsyncGenerator<number, void, void> { yield 2; }
}
const view: SyncOnly = new Both();
for await (const n of view) console.log(n);
//= 2

//# alone for await of, rejected next and rejected sync value have different cleanup
class Cursor {
    async next(): Promise<{done: boolean, value: number}> { throw new Error("next"); }
    async return() { console.log("wrong close"); return {done: true, value: 0}; }
}
class Data { [Symbol.asyncIterator]() { return new Cursor(); } }
try { for await (const n of new Data()) console.log(n); }
catch (e) { if (e instanceof Error) console.log(e.message); }
async function reject(e: Error): Promise<number> { throw e; }
const reason = new Error("value");
function* source(): Generator<Promise<number>, void, void> {
    try { yield Promise.resolve(4); yield reject(reason); }
    finally { console.log("closed sync"); throw new Error("cleanup"); }
}
try { for await (const n of source()) console.log(n); }
catch (e) { console.log(e === reason); }
//= next
//= 4
//= closed sync
//= true

//# alone for await of, sync return awaits its result value
class Step {
    constructor(readonly done: boolean, readonly value: Promise<number>) {}
}
async function reject(): Promise<number> { console.log("closing"); throw new Error("close value"); }
class Cursor {
    next(): Step { return new Step(false, Promise.resolve(7)); }
    return(): Step { return new Step(true, reject()); }
}
class Data { [Symbol.iterator]() { return new Cursor(); } }
try { for await (const n of new Data()) { console.log(n); break; } }
catch (e) { if (e instanceof Error) console.log(e.message); }
//= 7
//= closing
//= close value

//# alone A `for await…of` loop is accepted in async functions, methods, arrows and generators, and at the program file's top level (sections 5 and 8.5).
async function inFunction(): Promise<void> { for await (const x of [1]) console.log(x); }
class Loop { async inMethod(): Promise<void> { for await (const x of [2]) console.log(x); } }
const inArrow = async (): Promise<void> => { for await (const x of [3]) console.log(x); };
async function* inGenerator(): AsyncGenerator<number, void, unknown> { for await (const x of [4]) yield x; }
await inFunction();
await new Loop().inMethod();
await inArrow();
for await (const x of inGenerator()) console.log(x);
for await (const x of [5]) console.log(x);
//= 1
//= 2
//= 3
//= 4
//= 5

//# alone It evaluates the source once and selects the represented `Symbol.asyncIterator` hook first
class Both {
    *[Symbol.iterator](): Generator<number, void, unknown> { yield 1; }
    async *[Symbol.asyncIterator](): AsyncGenerator<number, void, unknown> { yield 2; yield 3; }
}
function source(): Both { console.log("source"); return new Both(); }
for await (const x of source()) console.log(x);
//= source
//= 2
//= 3

//# level 3 alone For await uses the async hook even through a synchronous view.
class Both {
    *[Symbol.iterator](): Generator<number, void, unknown> { console.log("sync hook"); yield 1; }
    async *[Symbol.asyncIterator](): AsyncGenerator<number, void, unknown> { yield 2; }
}
interface OnlySync { [Symbol.iterator](): Generator<number, void, unknown>; }
async function all(source: OnlySync): Promise<void> { for await (const x of source) console.log(x); }
await all(new Both());
//= 2

//# An item or a yielded value of type unknown is awaited where it is a promise
const xs: unknown[] = [1, Promise.resolve(1), null];
for await (const x of xs) console.log(x === 1);
async function* g(x: unknown): AsyncGenerator<unknown> { yield x; }
for await (const x of g(Promise.resolve(1))) console.log(x === 1);
for await (const x of g("s")) console.log(x === "s");
//= true
//= true
//= false
//= true
//= true

//# alone A typed iterator may resume with a matching value
function send(i: Iterator<number, number, number>) { console.log(i.next(3).value); }
function* counter(): Generator<number, number, number> { const x = yield 1; return x; }
const cursor = counter(); cursor.next(); send(cursor);
//= 3

//# An empty generator can declare a callable intersection item.
type R = { a: 1 } & (() => void); function* g(): Generator<R, void, unknown> { }
console.log(g().next().done);
//= true

//# level 3 the value of an assignment whose pattern closes a class's iterator
class S { *[Symbol.iterator]() { try { yield 1; } finally { console.log("closed"); } } } let x = 0; const same = ([x] = new S());
console.log(x, same instanceof S);
//= closed
//= 1 true

//# alone protocol calls require fixed method slots and represented result fields
class Steps {
    next(): IteratorResult<number, number> { return { done: true, value: 1 }; }
    return(value: number): IteratorResult<number, number> { return { done: true, value: 1 }; }
}
class Source { [Symbol.iterator]() { return new Steps(); } }
async function* g() { yield* new Source(); }
//! iterator-protocol

//# alone protocol calls require fixed method slots and represented result fields
class Steps {
    next(): IteratorResult<number, number> { return { done: true, value: 1 }; }
    return(value: number): IteratorResult<number, number> { return { done: true, value: 1 }; }
}
class Source { [Symbol.iterator]() { return new Steps(); } }
for (const n of new Source()) break;
//! iterator-protocol

//# A consumer evaluates the source once and calls the hook once with that source as receiver.
class Source { tag = 5; *[Symbol.iterator](): Generator<number, void, unknown> { console.log("hook", this.tag); yield 1; } }
function source(): Source { console.log("source"); return new Source(); }
for (const x of source()) console.log(x);
const literal = { *[Symbol.iterator](): Generator<number, void, unknown> { console.log("object"); yield 2; } };
for (const x of literal) console.log(x);
//= source
//= hook 5
//= 1
//= object
//= 2

//# The method may be a generator method or return a cursor with a represented `next`, a method or a property that holds a function.
class ByMethod { n = 0; next(): IteratorResult<number, undefined> { return this.n++ === 0 ? { done: false, value: 1 } : { done: true, value: undefined }; } }
class ByProperty { n = 0; next = (): IteratorResult<number, undefined> => this.n++ === 0 ? { done: false, value: 2 } : { done: true, value: undefined }; }
class A { [Symbol.iterator](): ByMethod { return new ByMethod(); } }
class B { [Symbol.iterator](): ByProperty { return new ByProperty(); } }
for (const x of new A()) console.log(x);
for (const x of new B()) console.log(x);
//= 1
//= 2

//# A class cursor's `next` and `return` must be callable with no argument, so a required parameter is refused where the consumer supplies none.
class Cursor { next(sent: number): IteratorResult<number, undefined> { return { done: false, value: sent }; } }
class Source { [Symbol.iterator](): Cursor { return new Cursor(); } }
for (const x of new Source()) break;
//! TS2763

//# alone A union of iterables supplies all its items
function f(x: Iterable<number> | Iterable<string>): number { return [...x].length; }
console.log(f([1, 2]), f(new Set(["a"])));
//= 2 1

//# library declaration, yield star walks the live collection
const m = new Map<string, number>([["a", 1], ["b", 2]]);
const s = new Set<string>(["a", "b"]);
function* all() { yield* m.entries(); }
const seen: (string | number)[] = [];
for (const [k] of all()) {
    if (seen.length === 0) { m.delete("b"); m.set("c", 3); s.delete("b"); s.add("c"); }
    seen.push(k);
}
console.log(seen.join(" "));
//= a c

//# a loop over the slot sees what is added to or removed from the source meanwhile
function visit(xs: Iterable<number>, each: (x: number) => void): void { for (const x of xs) { console.log(x); each(x); } }
const array = [1, 2];
visit(array, x => { if (x === 1) array.push(3); });
function names(xs: Iterable<string>, each: () => void): void { for (const x of xs) { console.log(x); each(); } }
const set = new Set<string>(["a", "b"]);
names(set, () => { set.delete("b"); });
//= 1
//= 2
//= 3
//= a

//# A value of a built-in kind that enters a slot declared `Iterable<T>`
function count(xs: Iterable<unknown>): number { let n = 0; for (const x of xs) n += 1; return n; }
function* two(): Generator<number, void, unknown> { yield 1; yield 2; }
const map = new Map<string, number>([["a", 1]]);
console.log(count([1, 2]));
console.log(count("ab"));
console.log(count(new Set([1])));
console.log(count(map));
console.log(count(two()));
console.log(count(map.keys()));
console.log(count(map.values()));
console.log(count(map.entries()));
console.log(count(new Uint8Array(1)));
//= 2
//= 2
//= 1
//= 1
//= 2
//= 1
//= 1
//= 1
//= 1

//# level 3 and traps if a group took no part in it
function join(xs: Iterable<string>): string { return [...xs].join(" "); }
const match = /a(b)?/.exec("a");
if (match !== null) console.log(join(match));
//^ trap TypeMismatch: main.ts:3:38: LibraryHolds, a group of the pattern took no part

//# level 3 An iterator can be kept, and goes on where the last reader left it
const m = new Map([["a", 1], ["b", 2], ["c", 3]]);
const it = m.keys();
const first = it.next();
if (!first.done) console.log(first.value);
for (const k of it) { console.log(k); break; }
console.log([...it].join(), it.next().done);
const steps = [1, 2].entries();
for (let r = steps.next(); !r.done; r = steps.next()) console.log(r.value[0], r.value[1]);
class Tokens {
    private readonly it: ArrayIterator<string>;
    constructor(words: string[]) { this.it = words.values(); }
    next(): string { const r = this.it.next(); return r.done ? "end" : r.value; }
}
const t = new Tokens(["x", "y"]);
console.log(t.next(), t.next(), t.next());
const one = [4, 5].values();
const [p] = one;
console.log(p, one.next().value, one[Symbol.iterator]() === one);
//= a
//= b
//= c true
//= 0 1
//= 1 2
//= x y end
//= 4 5 true

//# The oldest key of a cache is read with one step
class Cache {
    private readonly entries = new Map<string, number>();
    constructor(private readonly size: number) { }
    set(key: string, value: number): void {
        this.entries.delete(key);
        this.entries.set(key, value);
        if (this.entries.size > this.size) {
            const oldest = this.entries.keys().next().value;
            if (oldest !== undefined) this.entries.delete(oldest);
        }
    }
    text(): string { return [...this.entries.keys()].join(); }
}
const c = new Cache(2);
c.set("a", 1); c.set("b", 2); c.set("a", 3); c.set("c", 4);
console.log(c.text());
//= a,c

//# A kept iterator reads the live source, and stays at its end once it has reached it
const xs = [1];
const it = xs.values();
xs.push(2);
console.log(it.next().value, it.next().value, it.next().done);
xs.push(3);
console.log(it.next().done);
const s = new Set(["a", "b", "c"]);
const names = s.values();
names.next();
s.delete("b"); s.add("d");
console.log([...names].join());
s.add("e");
console.log(names.next().done);
const m = new Map<string, number>([['a', 1]]);
const f = (): [string, number] => { m.clear(); return ['q', 1]; };
const [a = f(), b = f()] = m.entries();
console.log(a[0], b[0], m.size);
//= 1 2 true
//= true
//= c,d
//= true
//= a q 0

//# The iterator method of an array, a string, a Map or a Set is called where it is read
class Bag {
    private readonly items = new Map([["k", 1]]);
    [Symbol.iterator]() { return this.items[Symbol.iterator](); }
}
for (const [k, v] of new Bag()) console.log(k, v);
console.log([1, 2][Symbol.iterator]().next().value, [..."a😀"[Symbol.iterator]()].length, new Set([7])[Symbol.iterator]().next().value);
//= k 1
//= 1 2 7

//# alone The iterator hook of an array can be observed as a function
const read = [1][Symbol.iterator];
console.log(typeof read);
//= function

//# A built-in iterator has no optional return or throw method.
const it = [1, 2].values();
console.log(it.return?.(undefined));
//= undefined

//# A kept iterator is no array
const it = [1, 2].values();
console.log(it.length);
//! TS2339

//# A generic function gives back the iterator that it was given
function same<T extends Iterable<string>>(x: T): T { return x; }
console.log([...same(new Map([["k", 1]]).keys())].join());
//= k

//# alone A wider item type preserves a result value
const w: IteratorResult<number | string> = [1].values().next();
console.log(w.value);
//= 1

//# it is iterated or spread where it is made, or given there to a slot declared `Iterable<T>`, or to a parameter `T extends …
function count(xs: Iterable<unknown>): number { return [...xs].length; }
function counted<T extends Iterable<unknown>>(xs: T): number { let n = 0; for (const x of xs) n += 1; return n; }
const map = new Map<string, number>([["a", 1]]);
const set = new Set<number>([5]);
for (const [key, value] of map.entries()) console.log(key, value);
for (const index of ["x"].keys()) console.log(index);
for (const value of set.values()) console.log(value);
console.log([...map.keys()].join());
console.log([...["x", "y"].entries()].length);
console.log(count(set.keys()));
console.log(counted(map.values()));
//= a 1
//= 0
//= 5
//= a
//= 2
//= 1
//= 1

//# A union whose members can all be iterated as one `Iterable<T>` enters such a slot too, by the member it holds.
function count(xs: Iterable<string>): number { return [...xs].length; }
function pass(xs: string[] | Iterable<string>): number { return count(xs); }
console.log(pass(["a", "b"]), pass(new Set(["a"])));
//= 2 1

//# in declare global, any member other than an interface or a type alias
export {}; declare global { var ambient: number }
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.

//# in declare global, any member other than an interface or a type alias
export {}; declare global { class C {} }
//! Adding declarations with 'declare global' is not in Caldril at level 4. Export the type or value from a file and import it where needed.

//# var (scoped to its whole function, hoisted, declarable twice)
async function* f() { for await (var n of [1]) yield n; }
//! A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.

//# var (scoped to its whole function, hoisted, declarable twice)
async function f() { for await (var n of [1]) console.log(n); }
//! A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.

//# a generator yields in a loop over a Map and a Set, which sees what is added and deleted meanwhile
const m = new Map<string, number>([["a", 1], ["b", 2], ["c", 3]]);
function* entries(): Generator<string> {
    for (const [k, v] of m) {
        const more = yield `${k}${v}`;
        yield k;
    }
}
const seen: string[] = [];
for (const s of entries()) {
    seen.push(s);
    if (s === "a1") { m.delete("b"); m.set("d", 4); }
}
console.log(seen.join());
const set = new Set([1, 2, 3]);
function* items(): Generator<number> { for (const x of set) { if (x === 2) continue; yield x; if (x === 9) break; } yield -1; }
const it = items();
console.log(it.next().value);
set.add(9); set.add(10); set.delete(3);
console.log([...it].join());
//= a1,a,c3,c,d4,d
//= 1
//= 9,-1

//# a generator yields in a loop over the keys, values and entries of a Map, a Set and an array
const m = new Map<string, number>([["a", 1], ["b", 2]]);
const set = new Set(["x", "y"]);
const xs = [5, 6];
function* all(): Generator<string | number> {
    for (const k of m.keys()) yield k;
    for (const v of m.values()) { yield v; if (v === 1) m.set("late", 7); }
    for (const e of m.entries()) { yield e[0]; yield e[1]; }
    for (const { 0: k, length } of m) { yield k; yield length; }
    for (const x of set.values()) yield x;
    for (const [a, b] of set.entries()) { yield a; yield b; }
    for (const i of xs.keys()) yield i;
    for (const v of xs.values()) { yield v; if (v === 5) xs.push(8); }
    for (const [i, v] of xs.entries()) { yield i; yield v; if (v === 8) xs.push(9); }
}
console.log([...all()].join());
//= a,b,1,2,7,a,1,b,2,late,7,a,2,b,2,late,2,x,y,x,x,y,y,0,1,5,6,8,0,5,1,6,2,8,3,9

//# a generator's loop over a Map assigns its head, yields in the head's default and in the source, and nests
const m = new Map<string, number | undefined>([["a", 1], ["b", undefined]]);
function* g(): Generator<string, void, number> {
    let k = ""; let v: number | undefined = 0;
    for ([k, v] of m) yield `${k}:${v}`;
    for (const [key, value = yield "ask"] of m) yield `${key}=${value}`;
    outer: for (const [a] of m) for (const b of new Set([1, 2, 3])) {
        if (b === 2) continue outer;
        try { yield `${a}${b}`; } finally { console.log("left", a, b); }
    }
    for (const x of (yield "which") === 1 ? new Set(["one"]) : new Set(["two"])) yield x;
}
const it = g();
let step = it.next(0);
while (!step.done) { console.log(step.value); step = it.next(1); }
//= a:1
//= b:undefined
//= a=1
//= ask
//= b=1
//= a1
//= left a 1
//= b1
//= left b 1
//= which
//= one

//# a generator with a loop over a Map ends early by return and by throw
function* g(m: ReadonlyMap<string, number>): Generator<string, string> {
    try { for (const [k] of m) { try { yield k; } catch { yield "caught " + k; } } return "end"; } finally { console.log("cleanup"); }
}
const it = g(new Map([["a", 1], ["b", 2]]));
console.log(it.next().value, it.throw(new Error("x")).value, it.next().value, it.return("r").value, it.next().done);
//= cleanup
//= a caught a b r true

//# an async generator yields in a loop over a Map
async function* g(m: Map<string, Promise<number>>): AsyncGenerator<string> {
    for (const [k, p] of m) { yield k; const n = await p; yield String(n); m.delete("c"); }
}
const out: string[] = [];
for await (const s of g(new Map([["a", Promise.resolve(1)], ["b", Promise.resolve(2)], ["c", Promise.resolve(3)]]))) out.push(s);
console.log(out.join());
//= a,1,b,2

//# level 3 a generator yields in a loop over a type parameter's Map and over a typed array's iterators
class Table<M extends Map<string, number>> {
    m: M;
    constructor(m: M) { this.m = m; }
    size(): number { return this.m.size; }
}
const bytes = new Uint8Array([1, 2, 3]);
function* g(): Generator<number> {
    for (const [i, b] of bytes.entries()) { yield i * 10 + b; if (i === 0) bytes[2] = 7; }
    for (const b of bytes.values()) yield b;
    for (const i of bytes.keys()) yield i;
    for (const [, v] of new Table(new Map([["a", 4]])).m) yield v;
}
console.log([...g()].join());
//= 1,12,27,1,2,7,0,1,2,4

//# a function that returns a number or nothing
function f(b: boolean): number | void { if (b) return 1; }
const x = f(true); const y = f(false);
console.log(x, y, `${f(false)}`, f(true) ?? "none", f(false) ?? "none");
if (x !== undefined) console.log(x + 1);
if (typeof y === "number") console.log("number"); else console.log("nothing");
//= 1 undefined undefined 1 none
//= 2
//= nothing

//# a function that returns what a void function gives
function log(s: string): void { console.log(s); }
function f(b: boolean): string | void { if (b) return "s"; log("b"); }
console.log(f(true), f(false));
//= b
//= s undefined

//# a function type with void beside a number
type H = (n: number) => number | void;
const hs: H[] = [n => n + 1, n => { if (n > 5) return 2; console.log("h", n); return; }, () => 5];
for (const h of hs) { const r = h(1); console.log(r === undefined ? "u" : r); }
let k: H | undefined = hs[0];
console.log(k?.(4));
//= 2
//= h 1
//= u
//= 5
//= 5

//# alone a function that gives nothing is not one that gives a number or nothing
const quiet: () => void = () => { console.log("quiet"); };
const f: () => number | void = quiet;
//! = Caldril cannot yet compile using this function with a different parameter or return type. Write a function with the exact parameter and return types required here and call the original inside it.

//# a promise of a number or nothing
async function f(b: boolean): Promise<number | void> { if (b) return 1; }
console.log(await f(true), await f(false));
//= 1 undefined

//# void beside a type parameter
function first<T>(xs: T[]): T | void { if (xs.length > 0) return xs[0]; }
console.log(first([1]), first<string>([]));
//= 1 undefined

//# level 3 a generator's value that a pattern and a variable take
function* g(): Generator<number> { yield 1; yield 2; }
const it = g();
const { value, done } = it.next();
console.log(value, done);
const v = it.next().value; console.log(v);
let w: number | undefined | void; ({ value: w } = it.next()); console.log(w);
const { value: last = "no more" } = it.next(); console.log(last);
function next(from: Generator<number>): number | void { return from.next().value; }
console.log(next(g()));
async function* a(): AsyncGenerator<string> { yield "x"; }
const { value: text } = await a().next(); console.log(text);
//= 1 false
//= 2
//= undefined
//= no more
//= 1
//= x

//# a generator that yields nothing
function* g(): Generator<undefined> { yield; }
const { value, done } = g().next(); console.log(done); console.log(typeof value);
//= false
//= undefined

//# a variable, a field and a parameter hold a generator or nothing
function* g(n: number): Generator<number, string> { for (let i = 0; i < n; i++) yield i; return "end"; }
let x: Generator<number, string> | undefined;
console.log(x === undefined, x ? "yes" : "no");
x = g(2);
console.log(x.next().value, x ? "yes" : "no");
for (const v of x) console.log(v);
class Reader {
    it: Generator<number, string> | null = null;
    start(n: number): void { this.it = g(n); }
    all(): number[] { return this.it === null ? [] : [...this.it]; }
}
const r = new Reader(); console.log(r.all().length); r.start(3); console.log(r.all().join());
function count(it?: Generator<number, string>): number { if (!it) return -1; let n = 0; for (const _ of it) n++; return n; }
console.log(count(), count(g(4)));
const many = [g(1), undefined, g(2)]; let sum = 0;
for (const it of many) if (it) sum += [...it].length;
console.log(sum);
interface Slot { it?: Generator<number, string>; }
const slot: Slot = {}; slot.it = g(1); const { it } = slot; console.log(it.next().value, it === slot.it);
const m = new Map<string, Generator<number, string>>([["a", g(5)]]);
const got = m.get("a"); if (got !== undefined) console.log([...got].length); console.log(m.get("b") === undefined);
const held = x!; console.log(held.next().done);
const o: unknown = x; console.log(typeof o, typeof x, o === x);
//= true no
//= 0 yes
//= 1
//= 0
//= 0,1,2
//= -1 4
//= 3
//= 0 true
//= 5
//= true
//= true
//= object object true

//# an async generator or nothing
async function* g(): AsyncGenerator<number> { yield 1; yield 2; }
let x: AsyncGenerator<number> | null = null;
const make = (b: boolean): AsyncGenerator<number> | null => b ? g() : null;
x = make(true);
if (x) for await (const v of x) console.log(v);
console.log(make(false) === null);
//= 1
//= 2
//= true

//# an assignment pattern takes a generator's result apart
function* g(): Generator<number, string> { yield 1; yield 2; return "end"; }
const it = g(); let v: number | string | undefined = 0; let d: boolean | undefined = false; const box: { v?: number | string } = {};
({ value: v, done: d } = it.next()); console.log(v, d);
({ value: box.v = 7 } = it.next()); console.log(box.v);
({ value: v, done: d = false } = it.next()); console.log(v, d);
//= 1 false
//= 2
//= end true

//# a call that gives nothing is undefined where a value or nothing is stored
function log(s: string): void { console.log("log", s); }
function f(b: boolean): string | void { if (b) return "s"; return log("b"); }
const a = f(true), b = f(false); console.log(a, b === undefined);
const h: { v: number | void } = { v: log("field") }; console.log(h.v === undefined);
let k: number | void = log("let"); console.log(k === undefined); k = 3; console.log(k);
const g = (): number | void => log("arrow"); console.log(g() === undefined);
async function p(b: boolean): Promise<number | void> { if (b) return 1; return log("async"); }
async function main() { console.log(await p(true)); const r = await p(false); console.log(r === undefined); }
await main();
//= log b
//= s true
//= log field
//= true
//= log let
//= true
//= 3
//= log arrow
//= true
//= 1
//= log async
//= true

//# a method of a union of classes that gives a number for one and nothing for the other
class A { m(s: string): void { console.log("a", s); } }
class B { m(s: string): number { console.log("b", s); return 1; } }
function f(x: A | B, o?: A | B): void {
  x.m("statement"); const r = x.m("value"); console.log(r === undefined, typeof r);
  o?.m("chain"); const q = o?.m("chain value"); console.log(q === undefined);
}
f(new A(), new B()); f(new B(), new A()); f(new B());
//= a statement
//= a value
//= true undefined
//= b chain
//= b chain value
//= false
//= b statement
//= b value
//= false number
//= a chain
//= a chain value
//= true
//= b statement
//= b value
//= false number
//= true

//# a generator where one of a wider item type is expected
function* numbers(): Generator<number, void, unknown> { yield 1; yield 2; yield 3; }
const wide: Generator<number | string, void, unknown> = numbers();
console.log(wide.next().value);
function show(g: Generator<number | string | undefined>): void { for (const v of g) console.log(typeof v, v); }
show(numbers());
const n = numbers(); const w: Generator<number | string> = n; console.log(n === w); w.next(); console.log([...n].join());
class Bag { items?: Generator<string | number | boolean>; constructor(items?: Generator<string | number | boolean>) { this.items = items; } }
const bag = new Bag(numbers()); if (bag.items) console.log([...bag.items].length);
let either: Generator<unknown> = numbers(); console.log([...either].length);
//= 1
//= number 1
//= number 2
//= number 3
//= true
//= 2,3
//= 3
//= 3

//# level 3 a generator of instances of a class where one of its base, or of an interface, is expected
interface Named { readonly name: string }
class Animal { constructor(readonly name: string) {} says(): string { return "..."; } }
class Dog extends Animal { override says(): string { return "woof"; } }
class Plant { name = "fern"; }
function* dogs(): Generator<Dog> { yield new Dog("rex"); yield new Dog("fido"); }
function* mixed(): Generator<Dog | Plant> { yield new Dog("ace"); yield new Plant(); }
function* literals(): Generator<{ name: string; age: number }> { yield { name: "ann", age: 3 }; }
function hear(g: Generator<Animal>): void { for (const a of g) console.log(a.says()); }
function names(g: Generator<Named>): string { let s = ""; for (const a of g) s += a.name + ";"; return s; }
function maybe(g: Generator<Named | undefined>): string { let s = ""; for (const a of g) s += a?.name + ";"; return s; }
hear(dogs()); console.log(names(dogs()), names(mixed()), names(literals()), maybe(mixed()));
const all: Named[] = [...names2()]; function names2(): Generator<Named> { return dogs(); }
console.log(all.length, all[1].name);
//= woof
//= woof
//= rex;fido; ace;fern; ann; ace;fern;
//= 2 fido

//# what a generator is sent, at a narrower type
function* g(): Generator<number, number, string | number> { const s = yield 1; console.log("sent", s); return 7; }
const v: Generator<number | boolean, number, number> = g();
console.log(v.next().value); const r = v.next(5); console.log(r.done, r.value);
//= 1
//= sent 5
//= true 7

//# alone a generator that is not sent all that the wider type may send
// spec: CMP-HIL-007(2)
function* g(): Generator<number, void, number> { const n = yield 1; console.log(n); }
const v: Generator<number, void, number | string> = g();
v.next();
//! Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is 'Generator<number, void, number>' and the destination is 'Generator<number, void, string | number>' at 'next'. Match the method parameter types at the declaration.

//# level 4 The wider view sends a string to a generator expecting a number
// spec: CMP-HIL-006(1,12)
function* g(): Generator<number, void, number> { const n = yield 1; console.log(n); }
const v: Generator<number, void, number | string> = g();
v.next();
v.next("bad");
//! Passing an argument outside the method's declared parameter type is not in Caldril at level 4. Accept every argument allowed by the exposed signature.

//# level 4 A writable generator view cannot expose readonly fields
interface Named { name: string }
class Dog { constructor(readonly name: string) {} }
function* dogs(): Generator<Dog> { yield new Dog("rex"); }
const g: Generator<Named> = dogs();
g.next();
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'Dog' and the destination is 'Named' at 'name'. Make a writable copy first.

//# level 2 A yielded object cannot be mutated through a writable view
interface Named { name: string }
class Dog { constructor(readonly name: string) {} }
function* dogs(): Generator<Dog> { yield new Dog("rex"); }
const g: Generator<Named> = dogs();
for (const d of g) { d.name = "changed"; console.log(d.name); }
//! Treating a readonly member as writable is not in Caldril at level 2. The source type is 'Dog' and the destination is 'Named' at 'name'. Make a writable copy first.

//# level 3 An async generator cannot expose a readonly member for writing
interface Named { name: string }
class Dog { constructor(readonly name: string) {} }
async function* dogs(): AsyncGenerator<Dog> { yield new Dog("rex"); }
const g: AsyncGenerator<Named> = dogs();
for await (const d of g) { d.name = "changed"; console.log(d.name); }
//! Treating a readonly member as writable is not in Caldril at level 3. The source type is 'Dog' and the destination is 'Named' at 'name'. Make a writable copy first.

//# level 4 A generator return value cannot expose a readonly member for writing
class Dog { readonly name = "rex"; }
interface Named { name: string; }
function* f(): Generator<number, Dog, unknown> { return new Dog(); }
const d: Generator<number, Named, unknown> = f(); const result = d.next();
if (result.done) { result.value.name = "bad"; console.log(result.value.name); }
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'Dog' and the destination is 'Named' at 'name'. Make a writable copy first.

//# alone Reading a generator through a wider name view preserves the item
interface Named { readonly name: string }
class Dog { constructor(readonly name: string) {} }
function* dogs(): Generator<Dog> { yield new Dog("rex"); }
const g: Generator<Named> = dogs();
for (const dog of g) console.log(dog.name);
//= rex

//# alone A yielded callback can accept a narrower argument
function* g(): Generator<(x: number) => void> { yield x => console.log(x); }
const v: Generator<(x: 1) => number | void> = g();
for (const f of v) console.log(f(1));
//= 1
//= undefined

//# alone an async generator where one of a wider item type is expected
interface Named { readonly name: string }
class Dog { constructor(readonly name: string) {} }
async function* numbers(): AsyncGenerator<number> { yield 1; yield 2; }
async function* dogs(): AsyncGenerator<Dog> { yield new Dog("rex"); }
async function show(g: AsyncGenerator<number | string>) { for await (const v of g) console.log(v); }
async function names(g: AsyncGenerator<Named>) { for await (const v of g) console.log(v.name); }
async function main() { await show(numbers()); await names(dogs()); }
await main();
//= 1
//= 2
//= rex

//# level 3 a function that gives a generator, where one of a wider item type is given
function* numbers(): Generator<number> { yield 1; yield 2; }
function each(make: () => Generator<number | string>): void { for (const v of make()) console.log(v); }
each(numbers); each(() => numbers());
const made: { [k: string]: () => Generator<number | string> } = { a: numbers }; each(made["a"]!);
//= 1
//= 2
//= 1
//= 2
//= 1
//= 2

//# generator, a closed generator has no more items and gives itself as its iterator
function* numbers(): Generator<number, number, unknown> { yield 1; yield 2; return 3; }
const it = numbers();
console.log(it[Symbol.iterator]() === it, [...numbers()].join());
for (const x of it) { console.log(x); break; }
for (const x of it) console.log("more", x);
console.log(it.next().done);
//= true 1,2
//= 1
//= true

//# async generator, the call runs nothing and return runs the cleanup after it has returned
async function* items(): AsyncGenerator<number, void, void> { console.log("body"); try { yield 1; } finally { console.log("cleanup"); } }
const it = items();
console.log("created");
await it.next();
const step = it.return();
console.log("returned");
await step;
//= created
//= body
//= returned
//= cleanup

//# for await of, a union of an async and another iterable is read as what the value is
async function show(xs: AsyncIterable<number> | Iterable<number>): Promise<void> { for await (const x of xs) { console.log(x); break; } }
async function first(xs: AsyncIterable<number>): Promise<void> { for await (const x of xs) { console.log(x); break; } }
async function* slow(): AsyncGenerator<number, void, unknown> { try { yield 1; yield 2; } finally { console.log("closed"); } }
await show([5]);
await show(slow());
await first(slow());
//= 5
//= 1
//= closed
//= 1
//= closed

//# level 3 alone well known iterator, a pattern position past the end without a default traps
class One { *[Symbol.iterator](): Generator<number, void, unknown> { yield 1; } }
const [a, b = 2] = new One();
console.log(a, b);
const [c, d] = new One();
console.log(c, d);
//^ trap InvalidArray: main.ts:4:11: InRange

//# level 3 an optional Symbol.asyncIterator method is used where the object has it
interface S { [Symbol.iterator](): Iterator<number>; [Symbol.asyncIterator]?(): AsyncIterator<number>; }
function sync(...xs: number[]): S { return { [Symbol.iterator]() { let i = 0; return { next() { return i < xs.length ? { done: false, value: xs[i++]! } : { done: true, value: undefined }; }, return() { console.log("sync closed"); return { done: true, value: undefined }; } }; } }; }
function both(...xs: number[]): S {
  return { [Symbol.iterator]() { console.log("not this one"); return { next() { return { done: true, value: undefined }; } }; },
    [Symbol.asyncIterator]() { let i = 0; return { async next() { return i < xs.length ? { done: false, value: xs[i++]! * 10 } : { done: true, value: undefined }; }, async return() { console.log("async closed"); return { done: true, value: undefined }; } }; } };
}
async function f(s: S, stop: number): Promise<void> { for await (const x of s) { console.log(x); if (x === stop) break; } }
async function main(): Promise<void> {
  await f(sync(1, 2), 0); await f(both(1, 2), 0); await f(sync(1, 2), 1); await f(both(1, 2), 10);
}
await main();
//= 1
//= 2
//= 10
//= 20
//= 1
//= sync closed
//= 10
//= async closed

//# alone yield* of an async generator over a source with an optional Symbol.asyncIterator
interface S { [Symbol.iterator](): Generator<number>; [Symbol.asyncIterator]?(): AsyncGenerator<number>; }
class Plain implements S { declare [Symbol.asyncIterator]?: () => AsyncGenerator<number>; *[Symbol.iterator](): Generator<number> { try { yield 1; yield 2; } finally { console.log("plain closed"); } } }
class Both implements S { *[Symbol.iterator](): Generator<number> { yield -1; } async *[Symbol.asyncIterator](): AsyncGenerator<number> { try { yield 3; yield 4; } finally { console.log("both closed"); } } }
async function* g(s: S): AsyncGenerator<number> { yield 0; yield* s; yield 9; }
async function main(): Promise<void> {
  for (const s of [new Plain(), new Both()]) {
    for await (const x of g(s)) console.log(x);
    for await (const x of g(s)) { console.log(x); if (x > 0) break; }
    const it = g(s); await it.next(); await it.next();
    try { await it.throw(new Error("stop")); } catch (e) { if (e instanceof Error) console.log("caught", e.message); }
  }
}
await main();
//= 0
//= 1
//= 2
//= plain closed
//= 9
//= 0
//= 1
//= plain closed
//= plain closed
//= caught stop
//= 0
//= 3
//= 4
//= both closed
//= 9
//= 0
//= 3
//= both closed
//= both closed
//= caught stop

//# yield* over a union of an async and another iterable
async function* all(xs: AsyncIterable<number> | Iterable<number>): AsyncGenerator<number, void, unknown> { yield* xs; }
async function* three(): AsyncGenerator<number> { yield 1; await Promise.resolve(); yield 2; yield 3; }
async function* list(xs: AsyncIterable<string> | string[]): AsyncGenerator<string> { yield* xs; yield* xs; }
async function* words(): AsyncGenerator<string> { yield "a"; }
async function main(): Promise<void> {
  for await (const v of all([4, 5])) console.log(v);
  for await (const v of all(three())) console.log(v);
  for await (const v of all(new Set([6]))) console.log(v);
  for await (const v of list(["x", "y"])) console.log(v);
  for await (const v of list(words())) console.log(v);
  const it = all(three()); console.log((await it.next()).value, (await it.return()).done, (await it.next()).done);
}
await main();
//= 4
//= 5
//= 1
//= 2
//= 3
//= 6
//= x
//= y
//= x
//= y
//= a
//= 1 true true

//# level 4 An iterator that omits the optional async method cannot promise its type
// spec: CMP-HIL-006(1,12)
interface S { [Symbol.iterator](): Generator<Promise<number>>; [Symbol.asyncIterator]?(): AsyncGenerator<number>; }
class Plain { *[Symbol.iterator](): Generator<Promise<number>> { yield Promise.resolve(1); yield Promise.resolve(2); } }
class Both { *[Symbol.iterator](): Generator<Promise<number>> { yield Promise.resolve(0); } async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 3; yield 4; } }
async function* g(s: S): AsyncGenerator<string> { for await (const x of s) { yield "a" + x; yield "b" + x; } }
async function sum<T extends S>(s: T): Promise<number> { let n = 0; for await (const x of s) n += x; return n; }
async function main(): Promise<void> {
  for await (const x of g(new Plain())) console.log(x);
  for await (const x of g(new Both())) console.log(x);
  console.log(await sum(new Plain()), await sum(new Both()));
}
await main();
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Plain' and the destination is 'S'. Declare the optional member in the source type.

//# level 4 A source declaring both protocols may implement just the synchronous one
// spec: CMP-HIL-006(1,12)
interface S { [Symbol.iterator](): Generator<Promise<number>>; [Symbol.asyncIterator]?(): AsyncGenerator<number>; }
class Plain { declare [Symbol.asyncIterator]?: () => AsyncGenerator<number>; *[Symbol.iterator](): Generator<Promise<number>> { yield Promise.resolve(1); yield Promise.resolve(2); } }
class Both { *[Symbol.iterator](): Generator<Promise<number>> { yield Promise.resolve(0); } async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 3; yield 4; } }
async function* g(s: S): AsyncGenerator<string> { for await (const x of s) { yield "a" + x; yield "b" + x; } }
async function sum<T extends S>(s: T): Promise<number> { let n = 0; for await (const x of s) n += x; return n; }
async function main(): Promise<void> {
  for await (const x of g(new Plain())) console.log(x);
  for await (const x of g(new Both())) console.log(x);
  console.log(await sum(new Plain()), await sum(new Both()));
}
await main();
//= a1
//= b1
//= a2
//= b2
//= a3
//= b3
//= a4
//= b4
//= 3 7

//# alone An optional async iterator and a required synchronous iterator may yield different item types
interface S { [Symbol.iterator](): Iterator<number>; [Symbol.asyncIterator]?(): AsyncIterator<string>; }
async function f(s: S): Promise<void> { for await (const x of s) console.log(x); }
class Sync { [Symbol.asyncIterator]?(): AsyncIterator<string>; *[Symbol.iterator](): Generator<number> { yield 1; } }
class Both extends Sync { async *[Symbol.asyncIterator](): AsyncGenerator<string> { yield "async"; } }
await f(new Both()); await f(new Sync());
//= async
//= 1

//# alone An iterator with undeclared optional methods cannot be widened
class It implements Iterator<number> { next(): IteratorResult<number> { return { value: undefined, done: true }; } }
function asIterator(): Iterator<number> { return new It(); }
console.log(asIterator().next().done);
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'It' and the destination is 'Iterator<number, any, any>'. Declare the optional member in the source type.

//# alone an interface that extends Iterable with an optional Symbol.asyncIterator
interface S extends Iterable<number> { [Symbol.asyncIterator]?(): AsyncIterator<number>; }
class L implements S { declare [Symbol.asyncIterator]?: () => AsyncIterator<number>;
  constructor(readonly slow: boolean) {}
  [Symbol.iterator](): Iterator<number> { let i = 0; return { next: () => i < 2 ? { done: false, value: i++ } : { done: true, value: undefined } }; }
}
async function f(s: S): Promise<void> { for await (const x of s) console.log(x); }
await f(new L(true));
//= 0
//= 1

//# level 3 next, return and throw of a generator as values
// spec: CMP-HIL-014(1)
function* g(): Generator<number, string, number> { try { let n = 1; while (n < 100) n += yield n; return "big"; } catch (e) { return "caught"; } finally { console.log("closed"); } }
const it = g(); const step = it.next, stop = it.return; const { throw: fail } = g();
try { step(); } catch (e) { console.log(e instanceof TypeError); }
try { stop("early"); } catch (e) { console.log(e instanceof TypeError); }
console.log(it.next().value); console.log(it.next(4).value); console.log(it.next(5).value); console.log(it.return("early").value, it.next().done);
try { fail(new Error("not begun")); } catch (e) { console.log(e instanceof TypeError); }
try { g().throw(new Error("not begun")); } catch (e) { if (e instanceof Error) console.log(e.message); }
const other = g();
const o = { step: (n = 0) => other.next(n) }; console.log(o.step().value, o.step(200).value);
function* words(): Generator<string> { yield "a"; yield "b"; }
const w = words(); for (const f of [1, 2, 3].map(() => () => w.next())) console.log(f().value);
const last = g(); const send: (n: number) => unknown = n => last.next(n); send(0); send(1000);
//= true
//= true
//= 1
//= 5
//= 10
//= closed
//= early true
//= true
//= not begun
//= closed
//= 1 big
//= a
//= b
//= undefined
//= closed

//# level 3 next, return and throw of a generator that may be absent
// spec: CMP-HIL-014(1)
function* g(): Generator<number> { try { yield 1; yield 2; yield 3; } finally { console.log("closed"); } }
function f(it?: Generator<number>): void {
  console.log(it?.next().value, it?.next().value ?? "none"); it?.next(); const n = it?.next; console.log(n === undefined, it?.next().done); it?.return(undefined); console.log(it?.next().done, it?.next?.().value);
}
f(g()); f();
function side(): number { console.log("evaluated"); return 1; }
function s(it?: Generator<number, void, number>): void { it?.next(side()); try { it?.throw(new Error("stop")); } catch (e) { if (e instanceof Error) console.log(e.message); } }
function* h(): Generator<number, void, number> { yield 1; }
s(h()); s();
const m = new Map<string, Generator<number>>([["a", g()]]); console.log(m.get("a")?.next().value, m.get("b")?.next().value); console.log(m.get("a")!.next?.().value);
//= 1 2
//= closed
//= false true
//= true undefined
//= undefined none
//= true undefined
//= undefined undefined
//= evaluated
//= stop
//= 1 undefined
//= 2

//# level 3 Check next on an optional async generator and call it through the generator
// spec: CMP-HIL-014(1)
async function* g(): AsyncGenerator<number, string, unknown> { try { yield 1; yield 2; return "x"; } finally { console.log("closed"); } }
async function main(it?: AsyncGenerator<number, string, unknown>): Promise<void> {
  const step = it?.next; if (step === undefined || it === undefined) { console.log("none"); return; }
  console.log((await it.next()).value); console.log((await it.next?.()).done); const r = await it.return("early"); console.log(r.value, r.done);
}
await main(g()).then(() => main());
//= 1
//= false
//= closed
//= early true
//= none

//# a step of a generator beside undefined
function* g(): Generator<number, string> { yield 1; return "x"; }
const it = g(); let last: ReturnType<typeof it.next> | undefined; console.log(last === undefined);
last = it.next(); if (!last.done) console.log(last.value + 1);
const steps = new Map([["a", it.next()]]); const second = steps.get("a"); if (second !== undefined && second.done) console.log(second.value ?? "none"); console.log(steps.get("b")?.done);
//= true
//= 2
//= x
//= undefined

//# an overloaded method as a value takes every argument it is passed
class C { m(): number; m(x: number): number; m(x?: number): number { return x ?? -1; } }
const c = new C(); const f: (n: number) => number = c.m; console.log(f(3));
const h: (n: number) => number = x => c.m(x); console.log(h(4));
//= 3
//= 4

//# A kept iterator, or nothing, is held in a variable, a field and a parameter
function first(it: ArrayIterator<number> | undefined): number { return it?.next().value ?? -1; }
class Reader { private names: MapIterator<string> | undefined; private readonly m = new Map([["a", 1], ["b", 2]]);
  read(): string { this.names ??= this.m.keys(); const s = this.names.next(); if (s.done) { this.names = undefined; return "end"; } return s.value; } }
const r = new Reader(); console.log(first([7].values()), first(undefined), r.read(), r.read(), r.read(), r.read());
const m: Map<string, number> | undefined = new Map([["k", 5]]); const step = m?.entries().next(); console.log(step?.done, step?.value?.[0], [1, 2].keys().next().value);
//= 7 -1 a b end a
//= false k 0

//# A generator, or nothing, delegates to a kept iterator, and an iterable of either protocol to one of the two
function* some(g: Generator<number> | undefined, xs: ArrayIterator<string>): Generator<number | string> { if (g) yield* g; yield* xs; yield* new Set([true]).size === 1 ? [9] : []; }
function* one(): Generator<number> { yield 1; }
console.log([...some(one(), ["a", "b"].values())].join(), [...some(undefined, ["c"].values())].join());
async function* all(xs: AsyncIterable<number> | Iterable<number>): AsyncGenerator<number> { yield* xs; }
async function* later(): AsyncGenerator<number> { yield 3; }
async function main(): Promise<void> { for await (const x of all(new Map([["q", 4]]).values())) console.log(x); for await (const x of all(later())) console.log(x); }
await main();
//= 1,a,b,9 c,9
//= 4
//= 3

//# level 2 Refused for declaring getters or setters in object literals — A generator, or nothing, comes from an accessor, an overload and one of two functions
class Source { get items(): Generator<number> | undefined { return this.on ? this.make() : undefined; } constructor(private readonly on: boolean) {} private *make(): Generator<number> { yield 1; yield 2; } }
function pick(a: number): Generator<number> | undefined; function pick(a: string, b: number): Generator<number> | undefined; function pick(a: number | string, b = 0): Generator<number> | undefined { return typeof a === "number" ? new Source(true).items : b > 1 ? new Source(true).items : undefined; }
function none(): Generator<number> | undefined { return undefined; }
function sum(f: (() => Generator<number>) | (() => Generator<number> | undefined)): number { let n = 0; const xs = f(); if (xs) for (const x of xs) n += x; return n; }
console.log(sum(() => pick(1)!), sum(none), pick("a", 1) === undefined, new Source(false).items?.next().value, pick("a", 2)?.next().value);
const o = { get g(): Generator<number> | undefined { return pick(2); } }; const { g } = o; console.log(g?.next().value); const copy = { ...o }; console.log(copy.g?.next().value);
//! Declaring getters or setters in object literals is not in Caldril at level 2. Use a class getter or an explicit method.

//# A step of a generator is printed, spread and joined with another value
function* g(): Generator<number, string> { yield 1; return "r"; }
const it = g(); const a = it.next(), b = it.next(); console.log(a.value, a.done, b.value, b.done);
const steps = [it.next(), g().next()]; console.log(steps.map(s => s.done).join());
//= 1 false r true
//= true,false

//# alone A detached next method needs its receiver
const step = [1].values().next;
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# A built-in iterator has no optional return or throw method.
const it = [1].values(); console.log(it.return === undefined);
//= true

//# A built-in iterator has no optional return or throw method.
const it = new Set([1]).values(); console.log(it.throw?.(new Error("x")));
//= undefined

//# alone Optional chaining keeps the iterator receiver
console.log([1].values().next?.().value);
//= 1

//# alone A selected function may produce a generator or an array
function* g(): Generator<number> { yield 1; }
function sum(f: (() => Generator<number>) | (() => number[])): number { let n = 0; for (const x of f()) n += x; return n; }
console.log(sum(g), sum(() => [2, 3]));
//= 1 5

//# The iterator of an array, a Map or a Set that may be absent
function show(m?: Map<string, number>, xs?: readonly string[], s?: Set<number>, b?: Uint8Array): void {
  const e = m?.entries(), i = xs?.entries(), k = s?.keys(), v = b?.values(); if (e) for (const [a, n] of e) console.log(a, n);
  console.log(i?.next().value?.[1], k?.next().value, v?.next().value, xs?.keys().next().done, [...(m?.keys() ?? new Map<string, number>().keys())].join("+")); }
show(new Map([["a", 1], ["b", 2]]), ["x"], new Set([4]), new Uint8Array([6])); show();
//= a 1
//= b 2
//= x 4 6 false a+b
//= undefined undefined undefined undefined 

//# an absent collection or an empty array in a loop
function* g(): Generator<number> { yield 1; yield 2; }
function f(a?: number[], s?: Set<number>, m?: Map<string, number>, it?: Iterable<number>, gen?: Generator<number>, t?: Uint8Array): string {
  let r = ""; for (const x of a ?? []) r += x; for (const x of s ?? []) r += x; for (const [k, v] of m ?? []) r += k + v; for (const x of it ?? []) r += x; for (const x of gen ?? []) r += x; for (const x of t ?? []) r += x;
  return r + "|" + [...a ?? [], ...s ?? [], ...it ?? [], ...t ?? []].length + "|" + Math.max(0, ...s ?? []); }
console.log(f(), f([1], new Set([2]), new Map([["k", 3]]), [4], g(), new Uint8Array([5])));
//= |0|0 12k34125|4|2

//# a default after a collection that is there
const s: Set<number> | undefined = new Set([1, 2]); let n = 0; for (const x of s ?? []) n += x; console.log(n, [...s ?? []].length);
//= 3 2

//# level 3 a collection or an array by a condition, in a pattern and Array.from
const m = new Map<string, Set<string>>([["a", new Set(["x"])]]);
for (const k of ["a", "b"]) { for (const x of m.get(k) ?? []) console.log(k, x); for (const x of m.get(k)?.values() ?? []) console.log(x); for (const x of k === "a" ? m.get(k)! : []) console.log("c", x); for (const x of m.get(k) || []) console.log("o", x); }
const [first = "-"] = m.get("b") ?? []; const [other] = m.get("a") ?? []; console.log(first, other, Array.from(m.get("a") ?? []).length, new Set(m.get("b") ?? []).size);
//= a x
//= x
//= c x
//= o x
//= - x 1 0

//# level 3 a default with other items, and for await
function f(s?: Set<number>): string { let r = ""; for (const x of s ?? ["none"]) r += x; for (const x of s ?? [7, 8]) r += x; for (const x of s ?? new Set<number>([9])) r += x; return r; } console.log(f(), f(new Set([4])));
async function a(xs?: AsyncIterable<number>, p?: Promise<number>[]): Promise<void> { for await (const x of xs ?? []) console.log(x); for await (const x of p ?? []) console.log(x); } void a(); void a(undefined, [Promise.resolve(3)]);
//= none789 444
//= 3

//# several collections before an empty array
function f(a?: Set<number>, b?: number[], c?: Map<number, string>): string { let r = "";
  for (const x of a ?? b ?? []) r += x; for (const x of (a ?? b) ?? c?.keys() ?? []) r += x; for (const x of a ? a : b ? b : []) r += x;
  for (const x of a ?? (b ? b : [])) r += x; return r + [...(a ?? b ?? [])].join(); }
console.log(f(), f(new Set([1])), f(undefined, [2]), f(undefined, undefined, new Map([[3, ""]])));
//=  11111 22222 3

//# a default collection in generic code, yield* and an assigned pattern
class P { constructor(public n: number) {} }
function count<T>(xs?: Set<T>, ys?: ReadonlySet<T>): number { let n = 0; for (const x of xs ?? ys ?? []) n++; for (const _ of xs ?? []) n++; return n; }
function* all(xs?: Set<P>): Generator<P> { yield* xs ?? []; yield* xs ?? [new P(9)]; }
console.log(count<string>(), count(new Set(["a"])), [...all()].map(p => p.n).join(), [...all(new Set([new P(1)]))].map(p => p.n).join());
let a = 0; let b = 0; function g(s?: Set<number>): void { [a = 5, b = 6] = s ?? []; console.log(a, b); } g(); g(new Set([1]));
//= 0 2 9 1,1
//= 5 6
//= 1 6

//# a new collection from one that may be absent
function f(s?: Set<number>, m?: Map<string, number>, a?: number[]): string {
  return [new Set(s ?? []).size, new Set(a ?? []).size, new Set(s ?? a ?? []).size, new Map(m ?? []).size, new Uint8Array(s ?? []).length, new Set(s ? s : [7, 8]).size, new Set<number>(s ?? []).size, new Set([...s ?? [], ...a ?? []]).size].join(); }
console.log(f(), f(new Set([1]), new Map([["a", 1], ["b", 2]]), [1, 2, 3]));
//= 0,0,0,0,0,2,0,0 1,3,1,2,1,1,1,3

//# level 3 Promise.all over a Set that may be absent
async function f(s?: Set<Promise<number>>): Promise<void> { console.log((await Promise.all(s ?? [])).length); } void f(); void f(new Set([Promise.resolve(1)]));
//= 0
//= 1

//# a default collection as an argument
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; } function gen<T>(xs: Iterable<T>): T[] { return [...xs]; }
function f(s?: Set<number>): void { console.log(sum(s ?? []), gen(s ?? []).length, [0].concat([...s ?? []]).length); const xs: number[] = []; xs.push(...s ?? []); console.log(xs.length); } f(); f(new Set([1, 2]));
//= 0 0 1
//= 0
//= 3 2 3
//= 2

//# an object with its own iterator or an array
class Bag { items = [1, 2]; *[Symbol.iterator](): Generator<number> { yield* this.items; } }
interface Src { [Symbol.iterator](): Iterator<number>; }
class Own { [Symbol.iterator](): Iterator<number> { let n = 0; return { next: () => ++n > 2 ? { done: true, value: undefined } : { done: false, value: n } }; } }
function f(b?: Bag, s?: Src): string { let r = ""; for (const x of b ?? []) r += x; for (const x of s ?? []) r += x; return r; } console.log(f(), f(new Bag()), f(undefined, new Own()));
//=  12 12

//# matches, text or an array
function f(t: string, w?: string): string { let r = ""; for (const x of t.match(/\d/g) ?? []) r += x; for (const x of /(b)(c)/.exec(t) ?? []) r += x; for (const x of w ?? ["n"]) r += x; for (const m of t !== "" ? t.matchAll(/\d/g) : []) r += m[0]; return r; } console.log(f("1abc2"), f("", "xy"));
//= 12bcbcn12 xy

//# entries that may be absent
function f(m?: Map<string, number[]>, o?: Record<string, number>): string { let r = ""; for (const [k, v] of m?.entries() ?? []) r += k + v.length; for (const [i, k] of (m ? [...m.keys()] : []).entries()) r += i + k; for (const [k, v] of Object.entries(o ?? {})) r += k + v; for (const v of m?.get("a") ?? []) r += v; for (const [k] of m ?? new Map([["z", [1]]])) r += k; return r; }
console.log(f(), f(new Map([["a", [5]]]), { q: 1 }));
//= z a10aq15a

//# a loop over a generator or an array closes the generator
function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
function f(x?: Generator<number>): void { for (const v of x ?? []) { console.log(v); break; } const [a = 7] = x ?? []; console.log(a); } f(); f(g());
//= 7
//= 1
//= closed
//= 7

//# an interface with the members of Iterable beside it
interface Src { [Symbol.iterator](): Iterator<number>; }
function first(s: Src | undefined): number { if (s === undefined) return 0; for (const x of s) return x; return -1; }
function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
const it: Iterable<number> = [4, 5]; const s: Src = it; console.log(first(s), sum(s), sum([1, 2]), sum(new Set([7])));
//= 4 9 3 7

//# alone A set can share an iteration site with an empty array
function f(s?: Set<number>): number { const xs = s ?? []; let n = 0; for (const x of xs) n += x; return n; }
console.log(f(), f(new Set([1, 2])));
//= 0 3

//# yield* typed array
function* g(b: Uint8Array): Generator<number> { yield* b; yield* b.values(); yield* new Float64Array([1.5]); yield* b.keys(); for (const [i, v] of b.entries()) yield i + v; } console.log([...g(new Uint8Array([7, 8]))].join());
async function* a(b: Uint8Array): AsyncGenerator<number> { yield* b; } async function m(): Promise<void> { for await (const x of a(new Uint8Array([3]))) console.log(x); } await m();
//= 7,8,7,8,1.5,0,1,7,9
//= 3

//# level 3 resumed
function* g(b: Uint8Array): Generator<number, string> { yield* b; return "end"; }
const b = new Uint8Array([1, 2, 3]); const i = g(b); console.log(i.next().value); b[1] = 9; console.log(i.next().value, i.next().value, i.next().value);
const j = g(b); j.next(); const r = j.return("out"); console.log(r.done, r.value, j.next().done);
const k = g(b); k.next(); try { k.throw(new Error("x")); } catch (e) { console.log(e instanceof TypeError); }
function* h(b: BigInt64Array, u?: Uint8Array): Generator<bigint | number> { yield* b; yield* u ?? []; yield* u ?? new Uint8Array([4]); } console.log([...h(new BigInt64Array([5n]))].join());
function* w(b: Uint8Array): Generator<number | string> { yield* b; yield* b.keys(); } console.log([...w(b)].join());
//= 1
//= 9 3 end
//= true out true
//= true
//= 5,4
//= 1,9,3,0,1,2

//# union of classes
class A { n = 1; a = 1; } class B { n = 2; b = ""; } interface N { n: number; }
function sum(xs: Iterable<N>): number { let s = 0; for (const x of xs) s += x.n; return s + [...xs].length * 10; } const xs: (A | B)[] = [new A(), new B()]; console.log(sum(xs), sum(new Set(xs)), sum(new Map([["k", xs[0]]]).values()));
function* g(): Generator<A | B> { yield* xs; } console.log(sum(g())); const it: Iterable<N> = xs; for (const x of it) console.log(x === xs[0], x instanceof B); xs.push(new B()); console.log(sum(it));
//= 23 23 1
//= 3
//= true false
//= false true
//= 35

//# absent and three
class A { n = 1; } class B { n = 2; b = ""; m() { return 1; } } interface N { readonly n: number; } class C { constructor(public n: number, public c: boolean) {} m() { return 2; } }
function f(xs: Iterable<N | undefined>): string { let s = ""; for (const x of xs) s += x?.n; return s; } console.log(f([new A(), undefined, new B(), new C(5, true)] as (A | B | C | undefined)[]), f(new Set<B | C>([new B()])));
//= 1undefined25 2

//# generic
class A { n = 1; a = 1; } class B { n = 2; b = ""; } interface N { n: number; } const xs: (A | B)[] = [new A(), new B()];
function all<T extends N>(ys: Iterable<T>): number { let s = 0; for (const y of ys) s += y.n; return s; } function col<T>(ys: Iterable<T>): T[] { return [...ys]; } console.log(all(xs), col<N>(xs).map(x => x.n).join(), new Set<N>(xs).size, Array.from<N>(xs).length);
//= 3 1,2 2 2

//# a generator
function* g(): Generator<number> { yield 1; yield 2; } const it: Iterator<number> = g(); console.log(it.next().value, it.next().done);
//= 1 false

//# from iterable
const xs: Iterable<number> = [1, 2]; const it: Iterator<number> = xs[Symbol.iterator](); console.log(it.next().value); const r: IteratorResult<number> = it.next(); console.log(r.value);
function step(i: Iterator<number>): number { const r = i.next(); return r.done === true ? -1 : r.value; } console.log(step(it), step(xs[Symbol.iterator]()));
//= 1
//= 2
//= -1 1

//# iterators
function first(it: Iterator<number>): number { const r = it.next(); return r.done === true ? -1 : r.value; }
console.log(first([1, 2].values()), first(new Set([4]).values()), first(new Map([[5, 6]]).keys())); const it: Iterator<number> = [1, 2][Symbol.iterator](); it.next(); console.log(first(it), first(it), it.next().value);
const kept = [7, 8].values(); const a: Iterator<number> = kept; const b: Iterator<number> = kept; console.log(a.next().value, b.next().value, kept.next().done);
//= 1 4 5
//= 2 -1 undefined
//= 7 8 true

//# generic, wider, absent
function first<T>(it: Iterator<T>): T | undefined { const r = it.next(); return r.done === true ? undefined : r.value; } console.log(first(["a"].values()), first(new Map([["k", 1]]).entries())?.[1], first("xy"[Symbol.iterator]()), first("a1".matchAll(/\d/g))?.[0]);
const w: Iterator<number | string> = [1].values(); console.log(w.next().value);
interface N { n: number } class A { n = 3; a = 1; } const s: Iterator<N> = new Set([new A()]).values(); const r = s.next(); if (r.done !== true) console.log(r.value.n);
function opt(it?: Iterator<number>): number { if (it === undefined) return -1; const r = it.next(); return r.done === true ? -2 : r.value; } console.log(opt(), opt([5].values())); class H { constructor(public it: Iterator<number>) {} } console.log(new H([6].values()).it.next().value);
//= a 1 x 1
//= 1
//= 3
//= -1 5
//= 6

//# level 3 generator closes in a loop
function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
class G { [Symbol.iterator](): Iterator<number> { return g(); } } for (const x of new G()) { console.log(x); break; } const [a] = new G(); console.log(a, [...new G()].length);
const it: Iterator<number> = g(); it.next(); it.next(); const e = it.next(); console.log(e.done, e.value); class K { it: Iterator<number>; constructor(b: boolean) { if (b) this.it = g(); else this.it = [5].values(); } } console.log(new K(true).it.next().value, new K(false).it.next().value);
//= 1
//= closed
//= closed
//= closed
//= 1 2
//= closed
//= true undefined
//= 1 5

//# class iterator from values
class Bag { items = [1, 2]; [Symbol.iterator](): Iterator<number> { return this.items.values(); } } console.log([...new Bag()].join()); for (const x of new Bag()) { console.log(x); break; }
class M { m = new Map([["a", 1]]); [Symbol.iterator](): Iterator<[string, number]> { return this.m.entries(); } } for (const [k, v] of new M()) console.log(k, v);
//= 1,2
//= 1
//= a 1

//# results
const it = [1, 2].values(); const r: IteratorResult<number> = it.next(); console.log(r.done, r.value); let q = it.next(); q = it.next(); console.log(q.done, q.value); const last: IteratorResult<number> = it.next(); console.log(last.done, last.value);
function show(x: IteratorResult<string>): string { return x.done === true ? "end" : x.value; } console.log(show("ab"[Symbol.iterator]().next()), show(new Set<string>().values().next()), [show(["q"].values().next())].join());
function* g(): Generator<number, string> { yield 1; return "e"; } const s = g(); const a: IteratorResult<number, string | undefined> = s.next(); const b: IteratorResult<number, string | undefined> = s.next(); console.log(a.value, b.done, b.done === true ? b.value?.length : 0);
//= false 1
//= true undefined
//= true undefined
//= a end q
//= 1 true 1

//# a class passes the results on
class Skip implements Iterator<number, undefined> { declare return?: Iterator<number, undefined>['return']; declare throw?: Iterator<number, undefined>['throw']; private it = [1, 2, 3].values(); next(): IteratorResult<number, undefined> { const r = this.it.next(); if (r.done !== true && r.value === 2) return this.it.next(); return r; } [Symbol.iterator](): Iterator<number, undefined> { return this; } }
console.log([...new Skip()].join()); function take<T>(it: Iterator<T>): IteratorResult<T> { return it.next(); } console.log(take([4].values()).value); const m: IteratorResult<[string, number], undefined> = new Map([["a", 1]]).entries().next(); if (m.done !== true) console.log(m.value[0], m.value[1]);
//= 1,3
//= 4
//= a 1

//# alone An iterator retains its identity through two aliases
const kept = [1].values(); const a: Iterator<number> = kept; const b: Iterator<number> = kept; console.log(a === b);
//= true

//# alone An iterator retains its identity in a set
const kept = [1].values(); const s = new Set<Iterator<number>>(); s.add(kept);
console.log(s.has(kept));
//= true

//# an Iterator<T> that may be absent, and an assertion to one
function f(it?: Iterator<number>): number { if (it === undefined) return 0; return it ? 1 : 2; }
const kept = [1].values(); const a = kept as Iterator<number>; console.log(f(), f([1].values()), a.next().value);
//= 0 1 1

//# a kept iterator asserted to be an Iterator<T>, and its result
const kept = [1, 2].values(); const a = kept as Iterator<number>; console.log(a.next().value); const r = kept.next() as IteratorResult<number>; console.log(r.done, r.value); function f(it?: Iterator<number>): number { if (it === undefined) return 0; return it ? 1 : 2; } console.log(f(), f([1].values()));
const x = [3].values() satisfies Iterator<number>; console.log(x.next().value);
//= 1
//= false 2
//= 0 1
//= 3

//# an iterable or an array of other items
function f(xs: Iterable<number> | string[]): string { let r = ""; for (const x of xs) r += typeof x === "number" ? x + 1 : x + "!"; return r + [...xs].length; } console.log(f([1, 2]), f(["a"]), f(new Set([5])));
class Own { [Symbol.iterator](): Iterator<boolean> { let n = 0; return { next: () => ++n > 1 ? { done: true, value: undefined } : { done: false, value: true } }; } } function h(xs: Iterable<number> | Own): string { return [...xs].join(); } console.log(h([3]), h(new Own()));
//= 232 a!1 61
//= 3 true

//# an iterable, a string or an empty array
function g(xs?: Iterable<number> | string): string { let r = ""; for (const y of xs ?? []) r += y; return r; } console.log(g(), g([1]), g("xy"));
//=  1 xy

//# an iterable or a string as a wider iterable
function g(xs: Iterable<number> | string): string { const ys: Iterable<number | string> = xs; let r = ""; for (const y of ys) r += y; return r; } console.log(g([1]), g("xy"));
//= 1 xy

//# an iterable or an array as a wider iterable
function g(xs: Iterable<number> | string[]): string { const ys: Iterable<number | string> = xs; let r = ""; for (const y of ys) r += y; return r; } console.log(g([1]), g(["xy"]));
//= 1 xy

//# an array of the wider items by default
function g(xs?: Iterable<number> | string[]): string { const ys: Iterable<number | string> = xs ?? ["-"]; let r = ""; for (const y of ys) r += y; for (const y of xs ?? []) r += y; return r; } console.log(g(), g([1]), g(["xy"]));
//= - 11 xyxy

//# an Iterable<T> given as one of a wider item type
function f(xs: Iterable<string | number>): string { let r = ""; for (const x of xs) r += x; return r; } const a: Iterable<string> = ["p"]; const b: Iterable<number> = [4]; console.log(f(a), f(b));
//= p 4

//# objects, absent and live sources as a wider iterable
class Own { constructor(public log: string[]) {} [Symbol.iterator](): Iterator<number> { let n = 0; const log = this.log; return { next: () => ++n > 3 ? { done: true, value: undefined } : { done: false, value: n }, return: () => { log.push("ret"); return { done: true, value: undefined }; } }; } }
function f(xs: Iterable<string | number>, k: number): string { let r = ""; for (const x of xs) { r += x; if (r.length >= k) break; } return r; } const o = new Own([]); console.log(f(o, 9), f(o, 1), o.log.join());
interface N { n: number } class A { n = 1; a = 2; } const as: Iterable<A> = [new A()]; const ns: Iterable<N> = as; for (const x of ns) console.log(x.n);
function g(xs?: Iterable<number>): Iterable<number | undefined> | undefined { return xs; } console.log([...g([1]) ?? []].length, g() === undefined); const live = [1]; const li: Iterable<number> = live; const lw: Iterable<number | string> = li; live.push(2); console.log([...lw].join(), [...lw].length);
function pass<T>(xs: Iterable<T>): Iterable<T | string> { return xs; } console.log([...pass([1, 2])].length); const u: Iterable<unknown> = li; console.log([...u].length);
//= 123 1 ret
//= 1
//= 1 true
//= 1,2 2
//= 2
//= 2

//# an iterable of a class or an array of an interface
class C { n = 1; } interface N { n: number } function g(x: Iterable<N>): number { let s = 0; for (const v of x) s += v.n; return s; } function f(x: Iterable<C> | N[]): number { return g(x); } console.log(f([{ n: 5 }]), f([new C()] as C[]), f(new Set([new C()])));
//= 5 1 1

//# a generic class with its own iterator, in every place that iterates
class C<T> implements Iterable<T> { constructor(readonly a: T[]) {} [Symbol.iterator](): Iterator<T> { let i = 0; const a = this.a; return { next: (): IteratorResult<T> => i < a.length ? { value: a[i++], done: false } : { value: undefined, done: true } }; } }
const c = new C(["a", "b"]); console.log([...c].join()); const [p = "", q = ""] = c; console.log(p, q); const it = c[Symbol.iterator](); console.log(it.next().value, it.next().value, it.next().done);
function g<T>(c: C<T>): T[] { const r: T[] = []; for (const x of c) r.push(x); r.push(...c); const [f = undefined] = c; if (f !== undefined) r.push(f); return r; } console.log(g(c).join(), g(new C([1, 2])).join(), new Set(c).size, Array.from(c).length);
console.log(Math.max(...new C([4, 9])));
//= a,b
//= a b
//= a b true
//= a,b,a,b,a 1,2,1,2,1 2 2
//= 9

//# a generic class with its own iterator as a wider iterable, in a union and in yield*
class C<T> implements Iterable<T> { constructor(readonly a: T[]) {} [Symbol.iterator](): Iterator<T> { let i = 0; const a = this.a; return { next: (): IteratorResult<T> => i < a.length ? { value: a[i++], done: false } : { value: undefined, done: true } }; } }
const c = new C(["a", "b"]); const w: Iterable<string | number> = c; console.log([...w].join()); function f(u: C<number> | string[]): string { return [...u].join(); } console.log(f(["x"]), f(new C([1])));
function* y(c: C<string>): Generator<string> { yield* c; } console.log([...y(c)].join());
//= a,b
//= x 1
//= a,b

//# level 3 a generic class whose iterator is a generic class, left early and extended
class It<T> implements Iterator<T> { private i = 0; constructor(private readonly a: T[]) {} next(): IteratorResult<T> { return this.i < this.a.length ? { value: this.a[this.i++]!, done: false } : { value: undefined, done: true }; } return(): IteratorResult<T> { console.log("closed"); return { value: undefined, done: true }; } }
class C<T> { constructor(readonly a: T[]) {} [Symbol.iterator](): It<T> { return new It(this.a); } } class D extends C<number> { constructor() { super([7, 8]); } } class E<T> extends C<T[]> {}
for (const x of new C(["a", "b"])) { console.log(x); break; } for (const x of new D()) { console.log(x); break; } for (const [x] of new E([[1], [2]])) console.log(x);
function o(c?: C<number>): number { let s = 0; for (const x of c ?? []) s += x; return s; } console.log(o(), o(new C([1, 2]))); const it = new C([3])[Symbol.iterator](); console.log(it.next().value);
//= a
//= closed
//= 7
//= closed
//= 1
//= 2
//= 0 3
//= 3

//# level 3 a class whose iterator is a class, or nothing
class It implements Iterator<number> { private i = 0; constructor(private readonly a: number[]) {} next(): IteratorResult<number> { return this.i < this.a.length ? { value: this.a[this.i++]!, done: false } : { value: undefined, done: true }; } }
class C { constructor(readonly a: number[]) {} [Symbol.iterator](): It { return new It(this.a); } }
function o(c?: C): number { let s = 0; for (const x of c ?? []) s += x; return s; } console.log(o(), o(new C([1, 2])));
//= 0 3

//# level 3 a generator whose items are seen through another type, in a Map, a Set and a Record
function* g(): Generator<{ n: number }> { yield { n: 1 }; } type W = Generator<{ readonly n: number | string }>;
const all = new Map<string, W>([["k", g()]]); for (const x of all.get("k")!) console.log(x.n);
const m = new Map<string, W>(); m.set("k", g()); for (const x of m.get("k")!) console.log(x.n);
const r: Record<string, W> = { a: g() }; for (const x of r["a"]!) console.log(x.n);
const s = new Set<W>([g()]); for (const y of s) for (const x of y) console.log(x.n);
//= 1
//= 1
//= 1
//= 1

//# alone a generator whose items are seen through another type, in a promise
function* g(): Generator<{ n: number }> { yield { n: 1 }; } type W = Generator<{ readonly n: number | string }>;
const pr: Promise<W> = Promise.resolve(g()); await pr.then(y => { for (const x of y) console.log(x.n); });
//= 1

//# a typed array or nothing
function f(bytes: Uint8Array | null): number { let s = 0; for (const b of bytes ?? []) s += b; return s; } console.log(f(null), f(new Uint8Array([1, 2])));
//= 0 3

//# a generic class with its own iterator beside an iterator of a Map that generic code takes
class C<T> { constructor(readonly a: T[]) {} [Symbol.iterator](): Iterator<T> { let i = 0; const a = this.a; return { next: (): IteratorResult<T> => i < a.length ? { value: a[i++], done: false } : { value: undefined, done: true } }; } }
function g<T>(n: Iterator<T>): T | undefined { const k: Iterator<T> = n; const r = k.next(); return r.done === true ? undefined : r.value; }
for (const x of new C(["a"])) console.log(x); const m = new Map([["q", 1]]); const e: Iterator<[string, number]> = m.entries(); console.log(g(e)?.[1]);
//= a
//= 1

//# a union of string literals enters an Iterable as the string that it is
const k = [1].length > 0;
const s: "ab" | "c" = k ? "ab" : "c";
function count(xs: Iterable<string>): number { let n = 0; for (const x of xs) n += x.length; return n; }
console.log(count(s), count(k ? "ab" : "c"), Array.from(k ? "ab" : "c").join(), new Set(k ? "aab" : "c").size);
//= 2 2 a,b 2

//# level 3 a generic class with an iterator method is iterated by every construct
class S<T> { constructor(readonly l: T[]) {} [Symbol.iterator](): ArrayIterator<T> { return this.l.values(); } count(): number { let n = 0; for (const _ of this) n++; return n; } }
class R<T> extends S<T> { override [Symbol.iterator](): ArrayIterator<T> { return [...this.l].reverse().values(); } }
class Closed extends S<string> {}
const s = new S([3, 4]); for (const x of s) console.log(x);
const [a, ...r] = s; console.log(a, r, [...s], new Set(s).size, Math.max(...s), Array.from(s, x => x * 2), s.count(), s[Symbol.iterator]().next().value);
const each = <T>(v: S<T>): T[] => { const l: T[] = []; for (const x of v) l.push(x); return l; }; console.log(each(new R([1, 2])), each(new Closed(["q"])));
const sum = (i: Iterable<number>) => { let t = 0; for (const x of i) t += x; return t; }; console.log(sum(new R([1, 2])), [...new Closed(["z"])]);
//= 3
//= 4
//= 3 [4] [3, 4] 2 4 [6, 8] 2 3
//= [2, 1] ["q"]
//= 3 ["z"]

//# an iterator of its own in a generic class, and yield star over it
class Own<T> { constructor(readonly l: T[]) {} [Symbol.iterator](): Iterator<T> { let i = 0; const l = this.l; return { next: (): IteratorResult<T> => i < l.length ? { done: false, value: l[i++] } : { done: true, value: undefined } }; } }
function* all(): Generator<number> { yield* new Own([1, 2]); } console.log([...all(), ...new Own([3])]);
//= [1, 2, 3]

//# an empty list beside an object with an iterator method, and a union of a generic one with an array
class Items<T> { constructor(readonly l: T[]) {} [Symbol.iterator](): ArrayIterator<T> { return this.l.values(); } }
class Plain { readonly n = 1; [Symbol.iterator](): ArrayIterator<string> { return ["p"].values(); } }
const f = (o?: Items<number>, p?: Plain): string => { const l: string[] = []; for (const x of o ?? []) l.push(`${x}`); for (const x of p ?? []) l.push(x); return l.join(); };
console.log(f(new Items([1, 2]), new Plain()), f() === "", [...(new Items([3]) as Items<number> | undefined ?? [])]);
const h = (u: Items<number> | number[]): number => { let t = 0; for (const x of u) t += x; return t; }; console.log(h(new Items([1, 2])), h([3]));
//= 1,2,p true [3]
//= 3 3

//# an empty list, or an array, beside an open instance of a generic class
class Items<T> { constructor(readonly l: T[]) {} [Symbol.iterator](): ArrayIterator<T> { return this.l.values(); } }
function g<T>(o: Items<T> | undefined): T[] { const r: T[] = []; for (const x of o ?? []) r.push(x); const l = o ?? []; return l instanceof Items ? r : [...r, ...r]; }
console.log(g(new Items([1])), g<string>(undefined), g(new Items(["a", "b"])));
function last<T>(u: Items<T> | T[]): T | undefined { let n: T | undefined = undefined; for (const x of u) n = x; return n; }
console.log(last(new Items([1, 2])), last(["a", "b"]), last(new Items([{ q: 1 }])), last(new Items<number>([])));
//= [1] [] ["a", "b"]
//= 2 b { q: 1 } undefined

//# an empty list beside an open instance of a generic class, held and iterated
class Items<T> { constructor(readonly l: T[]) {} [Symbol.iterator](): ArrayIterator<T> { return this.l.values(); } }
function g<T>(o: Items<T> | undefined): number { let n = 0; const l = o ?? []; if (l instanceof Items) n++; for (const _ of l) n += 10; return n; }
console.log(g(new Items([1, 2])), g(undefined), g<string>(new Items(["a"])));
//= 21 0 11

//# level 3 a union of an open instance of a generic class and an array is iterated
class Items<T> { constructor(readonly l: T[]) {} [Symbol.iterator](): ArrayIterator<T> { return this.l.values(); } }
function g<T>(u: Items<T> | T[]): T[] { const r: T[] = []; for (const x of u) r.push(x); return r; }
console.log(g([1, 2]).join(), g(new Items(["a", "b"])).join(), g(new Items([{ n: 1 }]))[0]!.n);
//= 1,2 a,b 1

//# an empty list beside an instance of a class that has only an iterator method, which TypeScript takes for one
class Plain { [Symbol.iterator](): ArrayIterator<string> { return ["p"].values(); } }
const f = (p?: Plain): void => { for (const x of p ?? []) console.log(x); }; f(); f(new Plain());
//= p

//# alone A loop that waits takes values and promises of a type parameter
async function all<T>(xs: Iterable<T | Promise<T>>): Promise<T[]> { const o: T[] = []; for await (const x of xs) o.push(x); return o; }
class C<T> { constructor(private xs: (T | Promise<T>)[]) {} async all(): Promise<T[]> { const o: T[] = []; for await (const x of this.xs) o.push(x); return o; } }
async function gaps<T>(xs: (T | Promise<T> | null)[]): Promise<number> { let n = 0; for await (const x of xs) if (x === null) n++; return n; }
console.log((await all([1, Promise.resolve(2)])).join(), (await all(new Set(["a"]))).join(), (await new C([Promise.resolve("z"), "y"]).all()).join(), await gaps([1, null, Promise.resolve(2)]));
//= 1,2 a z,y 1

//# level 3 alone In generic code, an object that hides a `then` traps where a loop would wait for it
interface I { n: number }
class Bad { n = 1; then(f: () => void): void { f(); } }
async function all<T>(xs: Iterable<T | Promise<T>>): Promise<T[]> { const o: T[] = []; for await (const x of xs) o.push(x); return o; }
const hide = (x: I): I => x;
await all([hide(new Bad())]);
//^ trap TypeMismatch: main.ts:3:88: A promise is given an object whose type does not show that it has a 'then' method.

//# an Iterable of numbers as one of a wider type, also as an item of an array, converts each number
class Upto {
  constructor(readonly n: number) {}
  [Symbol.iterator](): Iterator<number> {
    let at = 0;
    const n = this.n;
    return {
      next(): IteratorResult<number> { return at < n ? { done: false, value: ++at } : { done: true, value: undefined }; },
      return(): IteratorResult<number> { console.log("closed"); return { done: true, value: undefined }; },
    };
  }
}
function* one(): Generator<number> { yield 1; }
function first(items: Iterable<number | string>): number | string { for (const item of items) return item; return "none"; }
const rows: readonly Iterable<number>[] = [one(), new Set([3]), new Upto(2)];
const wide: Iterable<Iterable<number | string>> = rows;
for (const row of wide) console.log([...row].join());
const items: Iterable<number> = new Upto(5);
console.log(first(items));
//= 1
//= 3
//= 1,2
//= closed
//= 1

//# An async generator awaits a yielded promise.
async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
const f = one;
for await (const x of f(Promise.resolve(1))) console.log(x);
//= 1

//# alone an async generator stored in a const
async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
const f = one;
for await (const x of f(1)) console.log(x + 1);
//= 2

//# level 3 alone an async generator of a T that is unknown waits for the promises in it
class G<T> { constructor(readonly xs: T[]) {} async *all(): AsyncGenerator<T, T | undefined, unknown> { for (const x of this.xs) yield x; return this.xs[0]; } }
const seen: unknown[] = [Promise.resolve("p"), 1, null, undefined, { a: 1 }];
for await (const x of new G(seen).all()) console.log(typeof x);
for await (const x of new G<number | null>([1, null]).all()) console.log(x);
const g = new G(seen).all(); await g.return(undefined);
const h = new G<string>(["a"]).all(); await h.next(); console.log((await h.next()).value);
//= string
//= number
//= object
//= undefined
//= object
//= 1
//= null
//= a

//# level 3 alone a rejected promise that a T hides is thrown by the async generator
async function* one<T>(x: T): AsyncGenerator<T, void, unknown> { yield x; }
const p: unknown = Promise.reject(new Error("no"));
try { for await (const x of one(p)) console.log(typeof x); } catch (e) { console.log((e as Error).message); }
//= no

//# level 3 An iterator and a generator that may be absent, in a parameter, a field, a Map and an array, and the steps that `?.` asks for
function sum(it: Iterable<number> | undefined, own?: ArrayIterator<number>): number { let n = 0; if (it) for (const x of it) n += x; if (own) for (const x of own) n += x; return n; }
console.log(sum([1, 2].values(), [3].values()), sum(undefined));
class Parser { tokens: ArrayIterator<string> | undefined; next(): string { return this.tokens?.next().value ?? "end"; } }
const p = new Parser(); console.log(p.next()); p.tokens = ["a"].values(); console.log(p.next(), p.next());
function* g(): Generator<number, string, number> { const x = yield 1; return "r" + String(x); }
let t: Generator<number, string, number> | undefined;
console.log(t?.next(1) === undefined);
t = g(); const r = t?.next(1);
console.log(r?.value, r?.done, t?.next(7)?.value, t?.return("q").value);
function* days(): Generator<Date> { yield new Date(5); }
const all = new Map<string, Generator<Date | string>>(); all.set("k", days());
for (const d of all.get("k")!) console.log(typeof d === "string" ? d : d.getTime());
const gs: (Generator<number> | undefined)[] = [undefined]; console.log(gs[0], all.get("q") === undefined);
//= 6 0
//= end
//= a end
//= true
//= 1 false r7 q
//= 5
//= undefined true

//# an asynchronous function returns the promise of what its Iterable<T> takes
const load = async (): Promise<Set<number>> => new Set([1, 2]);
async function plain(): Promise<Iterable<number>> { return load(); }
const pairs = async (): Promise<Map<string, number>> => new Map([["b", 1]]);
const arrow = async (): Promise<Iterable<readonly [string, number]>> => pairs();
async function one<T>(x: T): Promise<Set<T>> { return new Set([x]); }
async function open<T>(x: T): Promise<Iterable<T>> { try { return one(x); } finally { console.log("left"); } }
const fails = async (): Promise<string[]> => { throw new Error("no"); };
const caught = async (): Promise<Iterable<string>> => { try { return fails(); } catch { return []; } };
async function* each(): AsyncGenerator<Iterable<number>> { yield load(); }
console.log([...await plain()], [...await arrow()], [...await open("a")]);
try { await caught(); } catch (e) { console.log(String(e)); }
for await (const xs of each()) console.log([...xs]);
//= left
//= [1, 2] [["b", 1]] ["a"]
//= Error: no
//= [1, 2]

//# `yield*` and `for await` over a value that has one protocol or the other
type Source = readonly string[] | (() => Promise<Iterable<string>>) | AsyncIterable<string>;
async function* g(): AsyncGenerator<string> { yield "g"; }
async function* read(source: Source): AsyncGenerator<string> { if (typeof source === "function") yield* await source(); else yield* source; }
async function* open<T>(source: Iterable<T> | AsyncIterable<T>): AsyncGenerator<T> { yield* source; }
async function all<T>(source: Iterable<T> | AsyncIterable<T>): Promise<T[]> { const out: T[] = []; for await (const x of source) out.push(x); return out; }
console.log(await all(read(["a"])), await all(read(g())), await all(read(async () => new Set(["s"]))));
console.log(await all(open([1])), await all(open(g())), await all("ab"), await all(new Set([true])));
//= ["a"] ["g"] ["s"]
//= [1] ["g"] ["a", "b"] [true]

//# alone typeof distinguishes a string from other iterables
const f = (x: Iterable<string>): boolean => typeof x === "string";
console.log(f("a"));
//= true

//# level 3 What an iterator of the library gives as Iterator<T>, printed, listed, copied and destructured, has value and then done
const it: Iterator<number> = [1, 2, 3].values();
console.log(it.next(), Object.keys(it.next()));
const { done, ...rest } = it.next(), end = { ...it.next(), z: 1 }; console.log(done, rest, end);
function* g() { yield 1; } const r: IteratorResult<number, unknown> = g().next(); console.log(r);
const m: Iterator<[string, number]> = new Map([["a", 1]]).entries(); console.log([m.next(), m.next()]);
//= { value: 1, done: false } ["value", "done"]
//= false { value: 3 } { value: undefined, done: true, z: 1 }
//= { value: 1, done: false }
//= [{ value: ["a", 1], done: false }, { value: undefined, done: true }]

//# Instances from an iterator go into a list that may hold undefined, or their base class
class B { a = 1; } class C extends B { b = 2; }
const i = [new C(), new C()].values(); const y = [i.next().value]; y.push(...i); console.log(y.length, y[1]?.b);
function* g() { yield new C(); }
const s: (B | null)[] = [null, ...g()]; s.push(...g(), new B()); console.log(s.length, s[1]?.a);
const f: (C | undefined)[] = Array.from(g()); f.push(undefined); console.log(f.length);
//= 2 2
//= 4 1
//= 2

//# alone A generator of arrays can be read as a generator of iterables
function* g(): Generator<number[]> { yield [1]; }
const l: Generator<Iterable<number>>[] = [];
l.push(g());
for (const seq of l) for (const xs of seq) console.log([...xs].join());
//= 1

//# alone A generator function whose result type is an Iterable: a function, a method, a generic and an async one
function* f(n: number): Iterable<number> { for (let i = 0; i < n; i++) yield i; }
function* g<T>(xs: readonly T[], keep: (x: T) => boolean): Iterable<T> { for (const x of xs) if (keep(x)) yield x; }
async function* h(): AsyncIterable<string> { yield "a"; await Promise.resolve(); yield "b"; }
function* early(stop: boolean): Iterable<string> { yield "x"; if (stop) return; yield "y"; }
class Tree<T> { constructor(readonly v: T, readonly kids: Tree<T>[] = []) {} *walk(): Iterable<T> { yield this.v; for (const k of this.kids) yield* k.walk(); } }
console.log([...f(3)].join(), [...g(["a", "bb"], (s) => s.length > 1)].join(), [...early(true)].join(), [...early(false)].join());
for await (const s of h()) console.log(s);
console.log([...new Tree(1, [new Tree(2, [new Tree(3)]), new Tree(4)]).walk()].join());
interface Source { read(): Iterable<string> } class S implements Source { *read(): Iterable<string> { try { yield "1"; yield "2"; } finally { console.log("closed"); } } }
const s: Source = new S(); for (const x of s.read()) { console.log(x); break; }
const lazy: { all: () => Iterable<number | string> } = { all: function* () { yield 1; yield "two"; } }; for (const v of lazy.all()) console.log(typeof v, v);
const obj: Source = { *read() { yield "o"; } }; console.log([...obj.read()].join());
const again = f(2); console.log([...again].length, [...again].length);
//= 0,1,2 bb x x,y
//= a
//= b
//= 1,2,3,4
//= 1
//= closed
//= number 1
//= string two
//= o
//= 2 0

//# A generator written where a function that gives an Iterable is expected, in generic code too
class Q<T> { protected constructor(private readonly src: () => Iterable<T>) {}
  static from<T>(xs: Iterable<T>): Q<T> { return new Q(() => xs); }
  static range(a: number, b = Infinity): Q<number> { return new Q(function* () { for (let n = a; n < b; n++) yield n; }); }
  *[Symbol.iterator](): Generator<T> { yield* this.src(); }
  private then_<U>(step: (xs: Iterable<T>) => Iterable<U>): Q<U> { return new Q(() => step(this)); }
  map<U>(f: (x: T) => U): Q<U> { return this.then_(function* (xs) { for (const x of xs) yield f(x); }); }
  filter(f: (x: T) => boolean): Q<T> { return this.then_(function* (xs) { for (const x of xs) if (f(x)) yield x; }); }
  take(n: number): Q<T> { return this.then_(function* (xs) { if (n <= 0) return; let i = 0; for (const x of xs) { yield x; if (++i === n) return; } }); }
  first(): T | undefined { for (const x of this) return x; return undefined; } }
let seen = 0;
const q = Q.range(1).map((n) => { seen++; return n * n; }).filter((n) => n % 3 === 1);
console.log([...q.take(3)].join(), seen, q.first(), seen, [...Q.from(new Set(["a", "b"])).map((s) => s + "!")].join());
//= 1,4,16 4 1 5 a!,b!

//# A literal implements a method that gives an Iterable by a generator, a function or a method
interface Source { read(): Iterable<string> }
const a: Source = { read() { return new Set(["q"]); } }; console.log([...a.read()].join());
const b: Source = { read: function* () { yield "o"; } }; console.log([...b.read()].join());
const c: Source = { *read() { yield "o"; } }; console.log([...c.read()].join());
//= q
//= o
//= o

//# A function given as Symbol.iterator in a literal
const g2 = { [Symbol.iterator]: function* () { yield 1; yield 2; } };
for (const x of g2) console.log(x);
//= 1
//= 2

//# level 4 Array.isArray preserves the declared readonly element alternatives
// spec: CMP-HIL-006(1,9)
type V = number | boolean | readonly (string | number)[];
function all(v: V): string { let s = ""; for (const x of Array.isArray(v) ? v : [v]) s += x; return s; }
const tag: string[] = ["a", "b"], ns = [1, 2]; console.log(all(3), all(tag), all(ns), all(["q", 4]), all(true));
const either = (k: boolean, a: readonly (string | number)[], b: readonly (boolean | string)[]) => { let s = ""; for (const x of k ? a : b) s += x; return [...(k ? a : b)].length + s; };
console.log(either(true, tag, [true]), either(false, ns, tag), either(false, ns, [false, "x"]));
//= 3 ab 12 q4 true
//= 2ab 2ab 2falsex

//# level 4 Array.isArray alone does not prove the type of each element
function all(v: unknown): string { let s = ""; if (Array.isArray(v)) for (const x of v) s += x; return s; }
console.log(all([1, 2]));
//! Arithmetic on an `unknown` value is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.

//# level 4 Iteration does not check an any element before concatenating it
function join(v: readonly any[]): string { let s = ""; for (const x of v) s += x; return s; }
console.log(join([1, 2]));
//! Arithmetic on an unchecked `any` is not in Caldril at level 4. Narrow the value first. Convert strings explicitly and handle bigint separately.

//# level 4 Check the elements before concatenating from an unknown array
function join(v: unknown): string { let s = ""; if (Array.isArray(v)) for (const x of v) if (typeof x === "number") s += x; return s; }
console.log(join([1, 2]));
//= 12

//# level 4 Narrow the primitive alternatives before iterating the array union
// spec: CMP-HIL-006(1,9)
type V = number | boolean | readonly (string | number)[];
function all(v: V): string { let s = ""; for (const x of typeof v === "object" ? v : [v]) s += x; return s; }
const tag: string[] = ["a", "b"], ns = [1, 2]; console.log(all(3), all(tag), all(ns), all(["q", 4]), all(true));
const either = (k: boolean, a: readonly (string | number)[], b: readonly (boolean | string)[]) => { let s = ""; for (const x of k ? a : b) s += x; return [...(k ? a : b)].length + s; };
console.log(either(true, tag, [true]), either(false, ns, tag), either(false, ns, [false, "x"]));
//= 3 ab 12 q4 true
//= 2ab 2ab 2falsex

//# a lazy sequence on generators whose chunk and zip make larger instances of the class
class Seq<T> implements Iterable<T> {
  constructor(private readonly source: Iterable<T>) {}
  static of<T>(...items: T[]): Seq<T> { return new Seq(items); }
  static from<T>(items: Iterable<T>): Seq<T> { return new Seq(items); }
  static range(from: number, to: number, step = 1): Seq<number> { return new Seq((function* () { for (let i = from; i < to; i += step) yield i; })()); }
  [Symbol.iterator](): Iterator<T> { return this.source[Symbol.iterator](); }
  map<U>(f: (item: T, index: number) => U): Seq<U> {
    const source = this.source;
    return new Seq((function* () { let i = 0; for (const item of source) yield f(item, i++); })());
  }
  filter(keep: (item: T) => boolean): Seq<T> {
    const source = this.source;
    return new Seq((function* () { for (const item of source) if (keep(item)) yield item; })());
  }
  take(n: number): Seq<T> {
    const source = this.source;
    return new Seq((function* () { if (n <= 0) return; let i = 0; for (const item of source) { yield item; if (++i >= n) return; } })());
  }
  zip<U>(other: Iterable<U>): Seq<[T, U]> {
    const source = this.source;
    return new Seq((function* (): Generator<[T, U]> {
      const b = other[Symbol.iterator]();
      for (const item of source) { const step = b.next(); if (step.done === true) return; yield [item, step.value]; }
    })());
  }
  chunk(size: number): Seq<T[]> {
    const source = this.source;
    return new Seq((function* () { let part: T[] = []; for (const item of source) { part.push(item); if (part.length === size) { yield part; part = []; } } if (part.length > 0) yield part; })());
  }
  reduce<A>(f: (acc: A, item: T) => A, start: A): A { let acc = start; for (const item of this) acc = f(acc, item); return acc; }
  toArray(): T[] { return [...this.source]; }
}
console.log(Seq.range(0, 100).filter(x => x % 2 === 0).map(x => x * x).take(4).toArray().join());
console.log(Seq.of("a", "b", "c").zip([1, 2]).map(([a, b]) => a + b).toArray().join());
console.log(Seq.from(new Set([1, 2, 3, 4, 5])).chunk(2).map(c => c.join("+")).toArray().join(" "));
for (const [i, s] of Seq.of("x", "y").map((v, i): [number, string] => [i, v])) console.log(i, s);
console.log(Seq.range(1, 5).reduce((a, b) => a + b, 0), Math.max(...Seq.of(3, 9, 2)));
//= 0,4,16,36
//= a1,b2
//= 1+2 3+4 5
//= 0 x
//= 1 y
//= 10 9

//# a generic class that makes an instance of its own arrays
class Seq<T> implements Iterable<T> {
  constructor(private readonly source: Iterable<T>) {}
  [Symbol.iterator](): Iterator<T> { return this.source[Symbol.iterator](); }
  chunk(size: number): Seq<T[]> { const source = this.source; return new Seq((function* () { let part: T[] = []; for (const item of source) { part.push(item); if (part.length === size) { yield part; part = []; } } if (part.length > 0) yield part; })()); }
}
for (const c of new Seq([1, 2, 3]).chunk(2)) console.log(c.join());
//= 1,2
//= 3

//# level 3 a generic class whose methods nest its type parameter in arrays and tuples, without an iterator
class Seq<T> { constructor(readonly xs: T[]) {}
  chunk(n: number): Seq<T[]> { const out: T[][] = []; for (let i = 0; i < this.xs.length; i += n) out.push(this.xs.slice(i, i + n)); return new Seq(out); }
  indexed(): Seq<[number, T]> { return new Seq(this.xs.map((x, i): [number, T] => [i, x])); } }
console.log(new Seq([1, 2, 3]).chunk(2).xs.length, new Seq(["a"]).indexed().indexed().xs[0]![1][1]);
//= 2 a

//# free generator functions through pipe, which close their source
function* map<T, U>(xs: Iterable<T>, f: (x: T) => U): Generator<U> { for (const x of xs) yield f(x); }
function* filter<T>(xs: Iterable<T>, f: (x: T) => boolean): Generator<T> { for (const x of xs) if (f(x)) yield x; }
function* take<T>(xs: Iterable<T>, n: number): Generator<T> { let i = 0; if (n > 0) for (const x of xs) { yield x; if (++i >= n) return; } }
function* zip<A, B>(as: Iterable<A>, bs: Iterable<B>): Generator<[A, B]> { const b = bs[Symbol.iterator](); for (const a of as) { const s = b.next(); if (s.done === true) return; yield [a, s.value]; } }
function* naturals(): Generator<number> { let n = 0; try { while (true) yield n++; } finally { console.log("closed", n); } }
function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C { return g(f(a)); }
console.log([...take(filter(map(naturals(), x => x * 3), x => x % 2 === 1), 3)].join());
for (const [a, b] of zip(naturals(), ["x", "y"])) console.log(a, b);
console.log([...pipe(naturals(), xs => map(xs, x => x + 1), xs => take(xs, 3))].join());
//= closed 6
//= 3,9,15
//= 0 x
//= 1 y
//= closed 3
//= closed 3
//= 1,2,3

//# an async generator that pages through a source, left by break, return and throw
interface Page { items: string[]; next?: number }
const closed: string[] = [];
async function load(n: number): Promise<Page> { await Promise.resolve(); if (n === 3) throw new Error("page 3"); return n < 3 ? { items: [`${n}a`, `${n}b`], next: n + 1 } : { items: [] }; }
async function* pages(from: number): AsyncGenerator<string, number, string | undefined> {
  let cursor: number | undefined = from; let count = 0;
  try { while (cursor !== undefined) { const page: Page = await load(cursor); for (const item of page.items) { const say = yield item; if (say !== undefined) closed.push(say); count++; } cursor = page.next; } return count; }
  catch (e) { closed.push(e instanceof Error ? e.message : "?"); return -1; }
  finally { await Promise.resolve(); closed.push("finally"); }
}
async function main(): Promise<void> {
  for await (const x of pages(1)) { console.log(x); if (x === "2a") break; }
  for await (const x of pages(1)) console.log(x);
  const p = pages(0); console.log((await p.next()).value, (await p.next("hi")).value); const r = await p.return(7); console.log(r.done, r.value);
  const q = pages(0); await q.next(); const t = await q.throw(new Error("stop")); console.log(t.done, t.value);
  console.log(closed.join());
}
await main();
//= 1a
//= 1b
//= 2a
//= 1a
//= 1b
//= 2a
//= 2b
//= 0a 0b
//= true 7
//= true -1
//= finally,page 3,finally,hi,finally,stop,finally

//# alone generic code waits for the items of AsyncIterable<T> | Iterable<T>, whatever the source is
async function all<T>(xs: AsyncIterable<T> | Iterable<T>): Promise<T[]> { const out: T[] = []; for await (const x of xs) out.push(x); return out; }
async function* src(): AsyncGenerator<number> { yield 7; }
function* sync(): Generator<number> { yield 8; }
class C { *[Symbol.iterator](): Generator<number> { yield 9; } }
class D { [Symbol.iterator](): Iterator<number> { let i = 0; return { next(): IteratorResult<number> { return i++ < 2 ? { done: false, value: i } : { done: true, value: undefined }; } }; } }
class E { async *[Symbol.asyncIterator](): AsyncGenerator<string> { yield "e"; } }
class F<T> { constructor(readonly t: T) {} *[Symbol.iterator](): Generator<T> { yield this.t; } }
async function main(): Promise<void> {
  console.log((await all([1, 2])).join(), (await all(src())).join(), (await all("ab")).join(), (await all(sync())).join());
  console.log((await all(new C())).join()); console.log((await all(new D())).join()); console.log((await all(new E())).join()); console.log((await all(new F("f"))).join());
  console.log((await all(new Map([[1, "x"]]))).map(([k, v]) => k + v).join(";"), (await all(new Set([4]).values())).join());
}
await main();
//= 1,2 7 a,b 8
//= 9
//= 1,2
//= e
//= f
//= 1x 4

//# alone a generic class over an async or another source
class Flow<T> {
  constructor(private readonly source: AsyncIterable<T> | Iterable<T>) {}
  async *[Symbol.asyncIterator](): AsyncGenerator<T> { for await (const x of this.source) yield x; }
  private async *mapped<U>(f: (x: T) => U | Promise<U>): AsyncGenerator<U> { for await (const x of this.source) yield await f(x); }
  map<U>(f: (x: T) => U | Promise<U>): Flow<U> { return new Flow(this.mapped(f)); }
  async toArray(): Promise<T[]> { const out: T[] = []; for await (const x of this) out.push(x); return out; }
}
async function main(): Promise<void> { console.log((await new Flow([1, 2]).map(async x => x + 1).map(x => `#${x}`).toArray()).join()); }
await main();
//= #2,#3

//# yield* in generic code over AsyncIterable<T> | Iterable<T>
async function* cat<T>(...xs: (AsyncIterable<T> | Iterable<T>)[]): AsyncGenerator<T> { for (const x of xs) yield* x; }
async function* a(): AsyncGenerator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
async function main(): Promise<void> { for await (const x of cat(a(), [3], new Set([4]))) console.log(x); for await (const x of cat(a(), [3])) { console.log(x); break; } }
await main();
//= 1
//= 2
//= closed
//= 3
//= 4
//= 1
//= closed

//# an async generator as an AsyncIterable<T> in generic code
function id<U>(g: AsyncGenerator<U>): AsyncIterable<U> { return g; }
async function* a(): AsyncGenerator<number> { yield 1; yield 2; }
async function main(): Promise<void> { for await (const x of id(a())) console.log(x); }
await main();
//= 1
//= 2

//# alone A map lookup may miss a sequence
function* g(): Generator<number[]> { yield [1]; }
const m = new Map<string, Generator<Iterable<number>>>([["a", g()]]);
for (const x of m.get("a")!) console.log([...x].join());
//! The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.

//# alone An async sequence read needs a present entry and a handled promise
async function* g(): AsyncGenerator<number[]> { yield [1]; }
const m = new Map<string, AsyncGenerator<Iterable<number>>>([["a", g()]]);
async function main(): Promise<void> { for await (const x of m.get("a")!) console.log([...x].join()); }
main();
//! The non-null assertion operator `!` is not in Caldril at level 4. Test for null and undefined first.
//! Ignoring a promise without handling it is not in Caldril at level 4. Await the promise or use void to mark an intentional discard.

//# a class of lazy steps made from generator function expressions
class Seq<T> implements Iterable<T> {
  constructor(private readonly make: () => Iterator<T>) {}
  static from<T>(items: Iterable<T>): Seq<T> { return new Seq(() => items[Symbol.iterator]()); }
  [Symbol.iterator](): Iterator<T> { return this.make(); }
  map<U>(f: (item: T) => U): Seq<U> { const self = this; return new Seq(function* () { for (const x of self) yield f(x); }); }
  filter(f: (item: T) => boolean): Seq<T> { const self = this; return new Seq(function* () { for (const x of self) if (f(x)) yield x; }); }
  take(n: number): Seq<T> { const self = this; return new Seq(function* () { let i = 0; if (n > 0) for (const x of self) { yield x; if (++i === n) return; } }); }
  toArray(): T[] { return Array.from(this); }
}
const s = Seq.from([1, 2, 3, 4]).map(x => x * 2).filter(x => x > 2);
console.log(s.toArray().join(), s.take(1).toArray().join(), s.map(String).toArray().join("|"));
//= 4,6,8 4 4|6|8

//# a generator declared to return an Iterator<T>, as an argument
class Seq<T> implements Iterable<T> {
  constructor(private readonly make: () => Iterator<T>) {}
  static from<T>(items: Iterable<T>): Seq<T> { return new Seq(() => items[Symbol.iterator]()); }
  [Symbol.iterator](): Iterator<T> { return this.make(); }
  map<U>(f: (item: T) => U): Seq<U> { const self = this; return new Seq(function* (): Iterator<U> { for (const x of self) yield f(x); }); }
  toArray(): T[] { return Array.from(this); }
}
console.log(Seq.from([1, 2, 3, 4]).map(x => x * 2).toArray().join());
//= 2,4,6,8

//# an abstract iterator that a subclass writes as a generator
abstract class Lazy<T> implements Iterable<T> { abstract [Symbol.iterator](): Iterator<T>; first(): T | undefined { for (const x of this) return x; return undefined; } }
class Many<T> extends Lazy<T> { constructor(private xs: readonly T[]) { super(); } *[Symbol.iterator](): Iterator<T> { for (const x of this.xs) yield x; } }
console.log(new Many([1, 2, 3]).first(), [...new Many(["a"])].join());
//= 1 a

//# a literal whose generator iterator is declared to return an Iterator<T>
function twice<T>(xs: Iterable<T>): Iterable<T> { return { *[Symbol.iterator](): Iterator<T> { yield* xs; yield* xs; } }; }
console.log([...twice([1, 2])].join());
//= 1,2,1,2

//# alone async generators declared to return an AsyncIterator<T> or an AsyncIterable<T>
class Src { async *[Symbol.asyncIterator](): AsyncIterator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } } }
async function* gen(): AsyncIterable<string> { yield "x"; }
async function* gen2(): AsyncIterableIterator<string> { yield "y"; }
async function main(): Promise<void> { for await (const x of new Src()) { console.log(x); break; } for await (const x of new Src()) console.log(x); for await (const x of gen()) console.log(x); for await (const x of gen2()) console.log(x); }
await main();
//= 1
//= closed
//= 1
//= 2
//= closed
//= x
//= y

//# level 3 a generator declared as the wider Iterator<string | number> or Iterable<[K, V]>
class Bag implements Iterable<string | number> { constructor(private xs: number[]) {} *[Symbol.iterator](): Iterator<string | number> { yield "first"; yield* this.xs; } }
console.log([...new Bag([1, 2])].join(), Array.from(new Bag([])).length);
const [a, b, ...c] = new Bag([5, 6, 7]); console.log(a, b, c.join());
function* pairs<K, V>(m: Map<K, V>): Iterable<[K, V]> { for (const [k, v] of m) yield [k, v]; }
for (const [k, v] of pairs(new Map([["a", 1]]))) console.log(k, v);
console.log(Math.max(...new Set([1, 5, 2])), new Map(pairs(new Map([["q", 2]]))).get("q"));
//= first,1,2 1
//= first 5 6,7
//= a 1
//= 5 2

//# a tree that goes over its branches with yield* of an Iterator<T>
class Node2<T> { left: Node2<T> | undefined; right: Node2<T> | undefined; constructor(readonly value: T) {}
  *[Symbol.iterator](): Iterator<T> { if (this.left) yield* this.left; yield this.value; if (this.right) yield* this.right; } }
const root = new Node2(2); root.left = new Node2(1); root.right = new Node2(3); console.log([...root].join());
for (const x of root) { console.log(x); if (x === 2) break; }
//= 1,2,3
//= 1
//= 2

//# level 3 leaving a loop closes a generator declared to return an Iterable<T>
function* res(): Iterable<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
for (const x of res()) { console.log(x); break; }
const [f] = res(); console.log(f);
const s = res(); for (const x of s) { console.log("a", x); break; } for (const x of s) console.log("b", x);
//= 1
//= closed
//= closed
//= 1
//= a 1
//= closed

//# generator function expressions where a function gives an Iterable<T> or an Iterator<T>
const make: () => Iterable<number> = function* () { yield 1; yield 2; };
console.log([...make()].join());
interface Source { items(): Iterable<number>; cursor: () => Iterator<string> }
const src: Source = { *items() { yield 3; }, cursor: function* () { yield "c"; } };
console.log([...src.items()].join(), src.cursor().next().value);
function run(f: () => Iterable<number>): string { return [...f()].join(); }
console.log(run(function* () { yield 7; yield 8; }), run(() => [1, 2]), run(() => new Set([3])));
//= 1,2
//= 3 c
//= 7,8 1,2 3

//# a literal with a generator as [Symbol.iterator] is an Iterable<T>
function l(xs: number[]): Iterable<number> { return { *[Symbol.iterator]() { yield* xs; } }; }
for (const x of l([1, 2])) console.log(x);
//= 1
//= 2

//# functions in a literal that give an Iterator<T> and an Iterable<T>
interface S { cursor(): Iterator<number>; items(): Iterable<number> }
const s: S = { cursor: function* () { yield 4; }, items: () => new Set([1, 2]) };
console.log(s.cursor().next().value, [...s.items()].join());
const t: S = { cursor: () => [4].values(), items: function* () { yield 9; } };
console.log(t.cursor().next().value, [...t.items()].join());
//= 4 1,2
//= 4 9

//# level 3 a range as a literal with a generator
const range = (from: number, to: number): Iterable<number> => ({ *[Symbol.iterator]() { for (let i = from; i < to; i++) yield i; } });
const r = range(1, 4); console.log([...r].join(), [...r].join(), Math.max(...r), new Set(r).size, Array.from(r, x => x * 2).join());
const [a, ...b] = r; console.log(a, b.join());
//= 1,2,3 1,2,3 3 3 2,4,6
//= 1 2,3

//# a literal with an async generator is an AsyncIterable<T>
const lines: AsyncIterable<string> = { async *[Symbol.asyncIterator]() { try { yield "a"; yield "b"; } finally { console.log("done"); } } };
async function main(): Promise<void> { for await (const l of lines) { console.log(l); break; } for await (const l of lines) console.log(l); }
await main();
//= a
//= done
//= a
//= b
//= done

//# a literal with a generator, stored without a type first
const plain = { *[Symbol.iterator]() { yield 1; yield 2; } };
console.log([...plain].join()); const it: Iterable<number> = plain; console.log([...it].join());
function sum(xs: Iterable<number>): number { let t = 0; for (const x of xs) t += x; return t; }
console.log(sum(plain), sum({ *[Symbol.iterator]() { yield 5; yield 6; } }));
//= 1,2
//= 1,2
//= 3 11

//# an object of a type with an iterator and other members, from generators
interface Table { name: string; rows(): Iterable<string[]>; [Symbol.iterator](): Iterator<string> }
function table(name: string, rows: string[][]): Table { return { name, *rows() { for (const r of rows) yield r; }, *[Symbol.iterator]() { for (const r of rows) yield* r; } }; }
const t = table("t", [["a", "b"], ["c"]]); console.log(t.name, [...t].join(), [...t.rows()].map(r => r.length).join());
//= t a,b,c 2,1

//# a literal with a generator that yields one member of the item type
const mixed: Iterable<string | number> = { *[Symbol.iterator]() { yield 1; yield "x"; } }; console.log([...mixed].join());
const wide: Iterable<string | number> = { *[Symbol.iterator]() { yield 1; yield 2; } }; for (const w of wide) console.log(typeof w, w);
//= 1,x
//= number 1
//= number 2

//# lazy combinators that return a literal with a generator
class Seq<T> implements Iterable<T> {
  constructor(private readonly source: Iterable<T>) {}
  [Symbol.iterator]() { return this.source[Symbol.iterator](); }
  *flat<U>(f: (x: T) => Iterable<U>) { for (const x of this) yield* f(x); }
  groupBy<K>(key: (x: T) => K): Map<K, T[]> { const m = new Map<K, T[]>(); for (const x of this) { const k = key(x); const l = m.get(k); if (l) l.push(x); else m.set(k, [x]); } return m; }
  distinct(): Seq<T> { return new Seq(new Set(this)); }
  concat(...others: Iterable<T>[]): Seq<T> { const self = this; return new Seq({ *[Symbol.iterator]() { yield* self; for (const o of others) yield* o; } }); }
}
console.log([...new Seq([1, 2]).flat(x => [x, x])].join(), [...new Seq([1, 1, 2]).distinct()].join());
console.log([...new Seq([1]).concat([2], new Set([3]))].join(), new Seq(["a", "bb", "c"]).groupBy(s => s.length).get(1)?.join());
//= 1,1,2,2 1,2
//= 1,2,3 a,c

//# pipe with curried generator operators over an array
function pipe<A, B, C>(a: A, f: (a: A) => B, g: (b: B) => C): C { return g(f(a)); }
const map = <T, U>(f: (x: T) => U) => function* (xs: Iterable<T>): Generator<U> { for (const x of xs) yield f(x); };
const filter = <T>(f: (x: T) => boolean) => function* (xs: Iterable<T>): Generator<T> { for (const x of xs) if (f(x)) yield x; };
const sum = (xs: Iterable<number>): number => { let t = 0; for (const x of xs) t += x; return t; };
console.log(pipe([1, 2, 3], map((x: number) => x * 2), sum));
console.log([...pipe([1, 2, 3], map((x: number) => x * 2), filter((x: number) => x > 2))].join());
//= 12
//= 4,6

//# a function of an Iterable<number> stored where an array, a Set or a generator is passed
function* evens(xs: Iterable<number>): Generator<number> { for (const x of xs) if (x % 2 === 0) yield x; }
const f: (xs: number[]) => Generator<number> = evens; console.log([...f([1, 2, 4])].join());
const g: (xs: Set<number>) => Iterable<number> = evens; console.log([...g(new Set([6, 7, 8]))].join());
const h: (xs: Generator<number>) => Iterable<number> = evens; console.log([...h(evens([2, 3]))].join());
//= 2,4
//= 6,8
//= 2

//# level 3 a function of an Iterable<string> in a Record of functions of arrays, and given to map
const total = (xs: Iterable<string>): number => { let n = 0; for (const x of xs) n += x.length; return n; };
const byArray: Record<string, (xs: string[]) => number> = { total }; console.log(byArray["total"]!(["ab", "c"]));
const groups = [["a"], ["bb", "c"]]; console.log(groups.map(total).join());
//= 3
//= 1,3

//# pipe with named generators over an array, a Set and an endless generator
function pipe<A, B, C, D>(a: A, f: (a: A) => B, g: (b: B) => C, h: (c: C) => D): D { return h(g(f(a))); }
function* squares(xs: Iterable<number>): Iterable<number> { for (const x of xs) yield x * x; }
function take(n: number): (xs: Iterable<number>) => Iterable<number> { return function* (xs) { let i = 0; if (n <= 0) return; for (const x of xs) { yield x; if (++i >= n) return; } }; }
const toArray = <T>(xs: Iterable<T>): T[] => [...xs];
console.log(pipe([1, 2, 3, 4], squares, take(3), toArray).join());
console.log(pipe(new Set([1, 2, 3, 4]), squares, take(2), x => [...x].length));
function* nat(): Generator<number> { let i = 0; try { while (true) yield i++; } finally { console.log("closed"); } }
console.log(pipe(nat(), squares, take(3), xs => Array.from(xs).join("+")));
//= 1,4,9
//= 2
//= closed
//= 0+1+4

//# operators of type (xs: Iterable<A>) => Iterable<B>, composed
type Op<A, B> = (xs: Iterable<A>) => Iterable<B>;
const map = <A, B>(f: (a: A) => B): Op<A, B> => function* (xs) { for (const x of xs) yield f(x); };
const filter = <A>(f: (a: A) => boolean): Op<A, A> => function* (xs) { for (const x of xs) if (f(x)) yield x; };
const compose = <A, B, C>(f: Op<A, B>, g: Op<B, C>): Op<A, C> => xs => g(f(xs));
const op = compose(map((x: number) => x + 1), filter((x: number) => x % 2 === 0));
console.log([...op([1, 2, 3])].join(), [...op(new Set([5]))].join());
//= 2,4 6

//# a class that applies operators to the iterable it holds
class Flow<T> { constructor(private readonly xs: Iterable<T>) {} pipe<U>(op: (xs: Iterable<T>) => Iterable<U>): Flow<U> { return new Flow(op(this.xs)); } run(): T[] { return [...this.xs]; } }
function* twice<T>(xs: Iterable<T>): Iterable<T> { for (const x of xs) { yield x; yield x; } }
console.log(new Flow([1, 2]).pipe(twice).pipe(xs => { const out: string[] = []; for (const x of xs) out.push("n" + x); return out; }).run().join());
//= n1,n1,n2,n2

//# a function of an Iterable<Map> as one of an array of Maps, and one function stored twice
const lines = (xs: Iterable<Map<string, number>>): number => { let n = 0; for (const x of xs) n += x.size; return n; };
const k: (xs: Map<string, number>[]) => number = lines; console.log(k([new Map([["a", 1]])]));
const same = (f: (xs: number[]) => number, g: (xs: number[]) => number): boolean => f === g;
const s = (xs: Iterable<number>): number => [...xs].length; console.log(same(s, s));
//= 1
//= true

//# closing an iterator in generic code with return?.(undefined)
function first<T>(xs: Iterable<T>): T | undefined { const it = xs[Symbol.iterator](); const step = it.next(); it.return?.(undefined); return step.done === true ? undefined : step.value; }
console.log(first([1, 2]), first(new Set<string>()));
//= 1 undefined

//# it.return?.() closes a generator and leaves an array's iterator
function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
function peek(xs: Iterable<number>): void { const it = xs[Symbol.iterator](); console.log(it.next().value); it.return?.(); console.log(it.next().done); }
peek(g()); peek([5]);
//= 1
//= closed
//= true
//= 5
//= true

//# zip that closes both iterators in a finally
function zip<A, B>(a: Iterable<A>, b: Iterable<B>): Iterable<[A, B]> { return { *[Symbol.iterator]() { const x = a[Symbol.iterator](), y = b[Symbol.iterator](); try { while (true) { const p = x.next(), q = y.next(); if (p.done === true || q.done === true) return; yield [p.value, q.value] as [A, B]; } } finally { x.return?.(); y.return?.(); } } }; }
function* g(): Generator<number> { try { yield 1; yield 2; yield 3; } finally { console.log("closed"); } }
console.log([...zip(g(), ["a", "b"])].map(p => p.join()).join(";"));
//= closed
//= 1,a;2,b

//# return?.() of a generator, an array, a class and a literal without return
function* g(): Generator<number> { try { yield 1; } finally { console.log("fin"); } } const c: Iterator<number> = g(); c.next(); const r = c.return?.(); if (r !== undefined) console.log(r.done);
const it: Iterator<number> = [1, 2][Symbol.iterator](); it.next(); const n = it.return?.(undefined); console.log(n === undefined, it.next().value);
class Own implements Iterator<string> { declare throw?: Iterator<string>['throw']; n = 0; next(): IteratorResult<string> { return this.n++ < 3 ? { done: false, value: "v" + this.n } : { done: true, value: undefined }; } return(): IteratorResult<string> { console.log("own closed", this.n); this.n = 9; return { done: true, value: undefined }; } }
const o: Iterator<string> = new Own(); console.log(o.next().value); o.return?.(); console.log(o.next().done);
const lit: Iterator<string> = { next() { return { done: true, value: undefined }; } }; console.log(lit.return?.() === undefined);
//= fin
//= true
//= true 2
//= v1
//= own closed 1
//= true
//= true

//# await it.return?.() of an async iterator
async function* a(): AsyncGenerator<number> { try { yield 1; yield 2; } finally { console.log("aclosed"); } }
async function first<T>(xs: AsyncIterable<T>): Promise<T | undefined> { const it = xs[Symbol.asyncIterator](); const s = await it.next(); await it.return?.(); return s.done === true ? undefined : s.value; }
await first(a()).then(v => console.log(v));
//= aclosed
//= 1

//# a lazy sequence class with of, from, range, map, filter, flatMap, take, zip, chunk and reduce
class Seq<T> implements Iterable<T> {
  private constructor(private readonly source: () => Iterator<T>) {}
  static of<T>(...xs: T[]): Seq<T> { return new Seq(() => xs[Symbol.iterator]()); }
  static from<T>(xs: Iterable<T>): Seq<T> { return new Seq(() => xs[Symbol.iterator]()); }
  static range(a: number, b = Infinity, step = 1): Seq<number> { return new Seq(function* () { for (let i = a; i < b; i += step) yield i; }); }
  [Symbol.iterator](): Iterator<T> { return this.source(); }
  map<U>(f: (x: T, i: number) => U): Seq<U> { const self = this; return new Seq(function* () { let i = 0; for (const x of self) yield f(x, i++); }); }
  filter(f: (x: T) => boolean): Seq<T> { const self = this; return new Seq(function* () { for (const x of self) if (f(x)) yield x; }); }
  flatMap<U>(f: (x: T) => Iterable<U>): Seq<U> { const self = this; return new Seq(function* () { for (const x of self) yield* f(x); }); }
  take(n: number): Seq<T> { const self = this; return new Seq(function* () { if (n <= 0) return; let i = 0; for (const x of self) { yield x; if (++i >= n) return; } }); }
  zip<U>(o: Iterable<U>): Seq<[T, U]> { const self = this; return new Seq(function* (): Generator<[T, U]> { const it = o[Symbol.iterator](); for (const x of self) { const s = it.next(); if (s.done === true) return; yield [x, s.value]; } }); }
  chunk(n: number): Seq<T[]> { const self = this; return new Seq(function* () { let b: T[] = []; for (const x of self) { b.push(x); if (b.length === n) { yield b; b = []; } } if (b.length > 0) yield b; }); }
  reduce<A>(f: (a: A, x: T) => A, z: A): A { let a = z; for (const x of this) a = f(a, x); return a; }
  toArray(): T[] { return [...this]; }
}
console.log(Seq.range(0).filter(x => x % 2 === 0).map((x, i) => x * i).take(4).toArray().join());
console.log(Seq.of("a", "b", "c").zip(Seq.range(1)).map(([s, n]) => s + n).toArray().join());
console.log(Seq.from([1, 2, 3, 4, 5]).chunk(2).map(c => c.length).toArray().join(), Seq.of(1, 2).flatMap(x => [x, x * 10]).toArray().join());
console.log(Seq.from(new Map([["a", 1], ["b", 2]])).map(([k, v]) => k + v).reduce((a, x) => a + x, ""), Seq.from("héy").toArray().length);
//= 0,2,8,18
//= a1,b2,c3
//= 2,2,1 1,10,2,20
//= a1b2 3

//# level 3 alone an async source in pages, through async generators, left by take, return, throw and an error of the consumer
class Page<T> { constructor(readonly items: T[], readonly next: number | undefined) {} }
async function fetchPage(n: number): Promise<Page<string>> { console.log("fetch", n); return new Page([`p${n}a`, `p${n}b`], n < 3 ? n + 1 : undefined); }
async function* pages(): AsyncGenerator<Page<string>, void> { let n: number | undefined = 1; try { while (n !== undefined) { const p: Page<string> = await fetchPage(n); yield p; n = p.next; } } finally { console.log("released"); } }
async function* items(): AsyncIterable<string> { for await (const p of pages()) yield* p.items; }
async function* amap<T, U>(xs: AsyncIterable<T>, f: (x: T) => U | Promise<U>): AsyncGenerator<U> { for await (const x of xs) yield await f(x); }
async function* atake<T>(xs: AsyncIterable<T>, n: number): AsyncGenerator<T> { if (n <= 0) return; let i = 0; for await (const x of xs) { yield x; if (++i >= n) return; } }
async function collect<T>(xs: AsyncIterable<T>): Promise<T[]> { const out: T[] = []; for await (const x of xs) out.push(x); return out; }
async function main(): Promise<void> {
  console.log((await collect(atake(amap(items(), async s => s.toUpperCase()), 3))).join());
  const g = pages(); await g.next(); try { await g.throw(new Error("stop")); } catch (e) { console.log((e as Error).message); }
  const h = pages(); await h.next(); const r = await h.return(); console.log(r.done);
  try { for await (const x of items()) { if (x === "p1b") throw new Error("consumer"); } } catch (e) { console.log((e as Error).message); }
}
await main();
//= fetch 1
//= fetch 2
//= released
//= P1A,P1B,P2A
//= fetch 1
//= released
//= stop
//= fetch 1
//= released
//= true
//= fetch 1
//= released
//= consumer

//# level 2 Refused for accessing an object through `any` or `unknown` — chunk, zip, enumerate, concat and scan as generator functions
function* chunk<T>(xs: Iterable<T>, n: number): Generator<T[]> { let b: T[] = []; for (const x of xs) { b.push(x); if (b.length === n) { yield b; b = []; } } if (b.length > 0) yield b; }
function* zip<A, B>(a: Iterable<A>, b: Iterable<B>): Generator<[A, B]> { const i = a[Symbol.iterator](), j = b[Symbol.iterator](); for (;;) { const x = i.next(), y = j.next(); if (x.done === true || y.done === true) { i.return?.(); j.return?.(); return; } yield [x.value, y.value]; } }
function* enumerate<T>(xs: Iterable<T>): Generator<[number, T]> { let i = 0; for (const x of xs) yield [i++, x]; }
function* concat<T>(...xs: Iterable<T>[]): Generator<T> { for (const x of xs) yield* x; }
function* scan<T, A>(xs: Iterable<T>, f: (a: A, x: T) => A, z: A): Generator<A> { let a = z; for (const x of xs) yield (a = f(a, x)); }
console.log([...chunk([1, 2, 3], 2)].map(c => c.join("+")).join(), [...zip([1, 2], "ab")].map(([a, b]) => a + b).join());
for (const [i, [a, b]] of enumerate(zip(["x", "y"], new Set([1, 2])))) console.log(i, a, b);
console.log([...concat([1], new Set([2]), chunk([3], 1).next().value ?? [])].join(), [...scan([1, 2, 3], (a, x) => a + x, 0)].join());
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# a lazy class over generators with groupBy
class Lazy<T> { constructor(private readonly gen: () => Generator<T>) {} static of<T>(xs: readonly T[]): Lazy<T> { return new Lazy(function* () { yield* xs; }); }
  *[Symbol.iterator](): Generator<T> { yield* this.gen(); } map<U>(f: (x: T) => U): Lazy<U> { const g = this.gen; return new Lazy(function* () { for (const x of g()) yield f(x); }); }
  groupBy<K>(k: (x: T) => K): Map<K, T[]> { const m = new Map<K, T[]>(); for (const x of this) { const g = m.get(k(x)); if (g === undefined) m.set(k(x), [x]); else g.push(x); } return m; } }
const g = Lazy.of([1, 2, 3, 4]).map(x => x * 3).groupBy(x => x % 2 === 0 ? "even" : "odd"); for (const [k, v] of g) console.log(k, v.join());
//= odd 3,9
//= even 6,12

//# alone merging async generators and a literal with one
async function* ticker(n: number): AsyncGenerator<number> { for (let i = 0; i < n; i++) { await new Promise<void>(r => setTimeout(r, 1)); yield i; } }
async function* merge<T>(...xs: AsyncIterable<T>[]): AsyncGenerator<T> { for (const x of xs) yield* x; }
async function main(): Promise<void> { let t = 0; for await (const x of merge(ticker(3), ticker(2))) t += x; console.log(t); const src: AsyncIterable<number> = { async *[Symbol.asyncIterator]() { yield* ticker(2); } }; for await (const x of merge(src)) console.log(x); }
await main();
//= 4
//= 0
//= 1

//# a generator function that declares its Generator where an Iterable or an Iterator is expected
const o: Iterable<number> = { *[Symbol.iterator](): Generator<number> { yield 1; yield 2; } }; console.log([...o].join());
class S<T> { constructor(readonly f: () => Iterable<T>) {} } const s = new S<number | string>(function* (): Generator<number> { yield 7; }); for (const x of s.f()) console.log(x);
function mk<T>(xs: T[]): Iterable<T> { return { *[Symbol.iterator](): IterableIterator<T> { yield* xs; } }; } console.log([...mk(["a"])].join());
const g: () => Generator<number> = function* (): Generator<number> { yield 3; }; console.log(g().next().value);
//= 1,2
//= 7
//= a
//= 3

//# classes that override abstract methods which give an Iterable<T> of the class's own T
abstract class Source<T> { abstract read(): Iterable<T>; abstract pairs(): Iterable<[string, T]>; first(): T | undefined { for (const x of this.read()) return x; return undefined; } }
class Mem<T> extends Source<T> { constructor(private readonly xs: T[]) { super(); } read(): Iterable<T> { return this.xs; } *pairs(): Iterable<[string, T]> { let i = 0; for (const x of this.xs) yield ["k" + i++, x]; } }
class Num extends Mem<number> { override read(): Iterable<number> { return [42]; } }
for (const s of [new Mem([1, 2]), new Num([5])]) console.log(s.first(), [...s.pairs()].map(([k, v]) => k + v).join());
const s: Source<string> = new Mem(["a"]); console.log(s.first());
//= 1 k01,k12
//= 42 k05
//= a

//# alone an abstract AsyncIterable<T> of a generic class
abstract class Feed<T> { abstract items(): AsyncIterable<T>; async all(): Promise<T[]> { const out: T[] = []; for await (const x of this.items()) out.push(x); return out; } }
class One<T> extends Feed<T> { constructor(private x: T) { super(); } async *items(): AsyncIterable<T> { yield this.x; yield this.x; } }
await new One("z").all().then(r => console.log(r.join()));
//= z,z

//# level 3 an abstract method that gives a tree of the class's own T
interface Tree<T> { value: T; kids: Tree<T>[] } abstract class H<T> { abstract root(): Tree<T>; } class HH<T> extends H<T> { constructor(private v: T) { super(); } root(): Tree<T> { return { value: this.v, kids: [{ value: this.v, kids: [] }] }; } } const h: H<number> = new HH(3); console.log(h.root().kids[0]!.value);
//= 3

//# alone a generator of Iterables that yields arrays, strings, keys, generators and literals
function* rows(): Generator<Iterable<string>, void> { const a = ["x"]; yield a; yield "yz"; yield new Map([["m", 1]]).keys(); yield (function* () { yield "g"; })(); yield { *[Symbol.iterator]() { yield "o"; } }; }
for (const r of rows()) console.log([...r].join());
async function* arows(): AsyncGenerator<Iterable<number>> { yield [1, 2]; yield new Set([3]); } async function main(): Promise<void> { for await (const r of arows()) console.log([...r].join()); } await main();
//= x
//= y,z
//= m
//= g
//= o
//= 1,2
//= 3

//# a generator of Iterables in a generic class, and one of Iterators
class M<T> { *groups(xs: T[][]): Generator<Iterable<T>> { for (const x of xs) yield x; } } for (const g of new M<number>().groups([[1], [2, 3]])) console.log([...g].length);
function* it(): Generator<Iterator<number>> { yield [1, 2].values(); } for (const i of it()) console.log(i.next().value);
//= 1
//= 2
//= 1

//# a generator of Iterables or undefined, and one that returns an Iterable
function* g(): Generator<Iterable<number> | undefined> { yield [1]; yield undefined; } for (const x of g()) console.log(x === undefined ? "none" : [...x].join());
function* h(b: boolean): Generator<Iterable<number>, Iterable<number>> { yield b ? [1] : new Set([2]); return [3]; } const i = h(true); const p = i.next(); if (p.done === false) console.log([...p.value].join()); const q = i.next(); if (q.done === true && q.value !== undefined) console.log([...q.value].join());
//= 1
//= none
//= 1
//= 3

//# a kept function of an Iterable sees the array itself
const seen: number[][] = []; const keep = (xs: Iterable<number>): void => { for (const x of xs) seen.push([x]); };
const f: (xs: number[]) => void = keep; const a = [1]; f(a); a.push(2); f(a); console.log(seen.length);
//= 3

//# a lazy function kept as one of arrays sees what is added later
function* lazy(xs: Iterable<number>): Generator<number> { for (const x of xs) yield x; }
const g: (xs: number[]) => Generator<number> = lazy; const arr = [1, 2]; const it = g(arr); console.log(it.next().value); arr.push(3); arr[1] = 9; console.log(it.next().value, it.next().value, it.next().done);
//= 1
//= 9 3 true

//# level 3 a generator declared to return an Iterable<T> is iterated once
function* it2(): Iterable<number> { yield 1; yield 2; yield 3; } const x = it2(); const [p] = x; console.log(p, [...x].length);
const y = it2(); const i1 = y[Symbol.iterator](), i2 = y[Symbol.iterator](); console.log(i1.next().value, i2.next().value);
//= 1 0
//= 1 2

//# level 3 errors of the body and of the consumer with a declared Iterable<T>
function* bad(): Iterable<number> { yield 1; throw new Error("boom"); } try { for (const v of bad()) console.log(v); } catch (e) { console.log((e as Error).message); }
class E1 { *[Symbol.iterator](): Iterator<string> { try { yield "a"; } finally { console.log("fin"); } } } try { for (const v of new E1()) throw new Error(v); } catch (e) { console.log((e as Error).message); }
//= 1
//= boom
//= fin
//= a

//# unions, tuples and booleans from generators declared as an Iterable or an Iterator
function* m(): Iterable<string | number | undefined> { yield 1; yield undefined; yield "s"; } for (const v of m()) console.log(typeof v, v);
function* t(): Iterator<[string, number]> { yield ["a", 1]; } const tt = t().next(); if (tt.done !== true) { const [k, v] = tt.value; console.log(k, v); }
function* n(): Iterable<boolean> { yield true; yield false; } console.log([...n()].join());
//= number 1
//= undefined undefined
//= string s
//= a 1
//= true,false

//# a generator declared as an Iterable of Iterables
function* outer(): Iterable<Iterable<number>> { yield [1, 2]; yield new Set([3]); } for (const xs of outer()) console.log([...xs].join());
//= 1,2
//= 3

//# alone generators that carry out abstract and interface methods which give an Iterable
abstract class B<T> { abstract items(): Iterable<T>; all(): T[] { return [...this.items()]; } } class D extends B<number> { *items(): Iterable<number> { yield 1; yield 2; } } class F<T> extends B<T> { constructor(private x: T) { super(); } *items() : Iterable<T> { yield this.x; } } console.log(new D().all().join(), new F("q").all().join());
interface Repo { list(): AsyncIterable<string> } class Mem implements Repo { async *list(): AsyncIterable<string> { yield "m"; } } async function main(): Promise<void> { const r: Repo = new Mem(); for await (const s of r.list()) console.log(s); } await main();
//= 1,2 q
//= m

//# a library's own iterable interface, and its generators declared as an Iterable or an Iterator
import { count, type Lines, words, Bag, ticks, Tree } from "Lib/lib.ts";
console.log(count(["ab", "c"]), count(new Set(["d"])), count([...words()]));
const l: Lines = ["q"]; console.log(count(l), [...l].join());
const it = words(); for (const w of it) console.log(w);
const b = new Bag(["x", "y"]); console.log([...b].join()); for (const x of b) { console.log(x); break; }
async function main(): Promise<void> { for await (const t of ticks(2)) console.log(t); }
const t = new Tree(1); t.kids.push(new Tree(2)); console.log([...t].join());
await main();
//@ Lib/lib.ts
export interface Lines { [Symbol.iterator](): Iterator<string>; }
export function count(lines: Lines): number { let n = 0; for (const x of lines) n += x.length; return n; }
export function* words(): Iterable<string> { yield "one"; yield "two"; }
export class Bag { constructor(private readonly xs: string[]) {} *[Symbol.iterator](): Iterator<string> { try { for (const x of this.xs) yield x; } finally { console.log("end"); } } }
export async function* ticks(n: number): AsyncIterable<number> { for (let i = 0; i < n; i++) yield i; }
export class Tree { kids: Tree[] = []; constructor(readonly v: number) {} *[Symbol.iterator](): Iterator<number> { yield this.v; for (const k of this.kids) yield* k; } }
//= 3 1 6
//= 1 q
//= one
//= two
//= end
//= x,y
//= x
//= end
//= 1,2
//= 0
//= 1

//# a library's function of an Iterable passed as one of arrays
import { apply, total, range } from "Lib/lib.ts";
console.log(apply([1, 2], total)); const f: (xs: number[]) => number = total; console.log(f([3]), [...range(0, 3)].join());
//@ Lib/lib.ts
export function apply(xs: number[], f: (xs: number[]) => number): number { return f(xs); }
export function total(xs: Iterable<number>): number { let t = 0; for (const x of xs) t += x; return t; }
export const range = (a: number, b: number): Iterable<number> => ({ *[Symbol.iterator]() { for (let i = a; i < b; i++) yield i; } });
//= 3
//= 3 0,1,2

//# classes that override a library's method which gives an Iterable
import { Source } from "Lib/lib.ts";
class Mine extends Source { *items(): Iterable<string> { yield "m"; } } console.log(new Mine().all().join());
class Arr extends Source { items(): Iterable<string> { return ["a", "b"]; } } console.log(new Arr().all().join());
//@ Lib/lib.ts
export abstract class Source { abstract items(): Iterable<string>; all(): string[] { return [...this.items()]; } }
//= m
//= a,b

//# a library that closes the iterators it reads
import { zip, closeAll } from "Lib/lib.ts";
function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
console.log(zip(g(), ["a"]).join()); closeAll(g());
//@ Lib/lib.ts
export function zip(a: Iterable<number>, b: Iterable<string>): string[] { const x = a[Symbol.iterator](), y = b[Symbol.iterator](); const out: string[] = []; for (;;) { const p = x.next(), q = y.next(); if (p.done === true || q.done === true) break; out.push(p.value + q.value); } x.return?.(); y.return?.(); return out; }
export function closeAll(...xs: Iterable<number>[]): void { for (const x of xs) { const i = x[Symbol.iterator](); i.next(); i.return?.(undefined); } }
//= closed
//= 1a
//= closed

//# async generators that page through a source, with return and throw from the consumer
async function* pages(limit: number): AsyncGenerator<string[], number, void> { let n = 0; try { while (n < limit) { await Promise.resolve(); yield [`p${n}a`, `p${n}b`]; n++; } return n; } finally { console.log("source closed", n); } }
async function* items(src: AsyncIterable<string[]>): AsyncGenerator<string> { for await (const p of src) yield* p; }
async function* takeA<T>(src: AsyncIterable<T>, n: number): AsyncGenerator<T> { if (n <= 0) return; let i = 0; for await (const x of src) { yield x; if (++i >= n) return; } }
async function* mapA<T, U>(src: AsyncIterable<T>, f: (x: T) => U | Promise<U>): AsyncGenerator<U> { for await (const x of src) yield await f(x); }
async function collect<T>(src: AsyncIterable<T>): Promise<T[]> { const out: T[] = []; for await (const x of src) out.push(x); return out; }
async function main(): Promise<void> {
  console.log((await collect(takeA(items(pages(5)), 3))).join());
  console.log((await collect(mapA(items(pages(1)), async (x) => x.toUpperCase()))).join());
  const g = pages(3); const first = await g.next(); console.log(first.done === true ? "" : first.value.join()); const r = await g.return(9); console.log(r.done, r.value);
  const h = pages(3); await h.next(); try { await h.throw(new Error("stop")); } catch (e) { console.log(e instanceof Error ? e.message : "?"); } console.log((await h.next()).done);
  try { for await (const x of items(pages(2))) { if (x === "p1a") throw new RangeError("bad"); console.log(x); } } catch (e) { console.log(e instanceof RangeError); }
}
await main();
//= source closed 1
//= p0a,p0b,p1a
//= source closed 1
//= P0A,P0B
//= p0a,p0b
//= source closed 0
//= true 9
//= source closed 0
//= stop
//= true
//= p0a
//= p0b
//= source closed 1
//= true

//# level 3 alone a lazy Seq<T> of generators, with zip, chunk, flatMap and iterate
class Seq<T> implements Iterable<T> {
  private constructor(private readonly make: () => Iterator<T>) {}
  static from<T>(xs: Iterable<T>): Seq<T> { return new Seq<T>(() => xs[Symbol.iterator]()); }
  static of<T>(...xs: T[]): Seq<T> { return Seq.from(xs); }
  static iterate<T>(seed: T, next: (x: T) => T): Seq<T> { return new Seq<T>(function* () { let x = seed; for (;;) { yield x; x = next(x); } }); }
  [Symbol.iterator](): Iterator<T> { return this.make(); }
  map<U>(f: (x: T, i: number) => U): Seq<U> { const self = this; return new Seq<U>(function* () { let i = 0; for (const x of self) yield f(x, i++); }); }
  filter(p: (x: T) => boolean): Seq<T> { const self = this; return new Seq<T>(function* () { for (const x of self) if (p(x)) yield x; }); }
  take(n: number): Seq<T> { const self = this; return new Seq<T>(function* () { let i = 0; if (n > 0) for (const x of self) { yield x; if (++i >= n) return; } }); }
  chunk(n: number): Seq<T[]> { const self = this; return new Seq<T[]>(function* () { let b: T[] = []; for (const x of self) { b.push(x); if (b.length === n) { yield b; b = []; } } if (b.length > 0) yield b; }); }
  zip<U>(o: Iterable<U>): Seq<[T, U]> { const self = this; return new Seq<[T, U]>(function* () { const a = self[Symbol.iterator](), b = o[Symbol.iterator](); try { for (;;) { const x = a.next(), y = b.next(); if (x.done === true || y.done === true) return; yield [x.value, y.value]; } } finally { a.return?.(); b.return?.(); } }); }
  flatMap<U>(f: (x: T) => Iterable<U>): Seq<U> { const self = this; return new Seq<U>(function* () { for (const x of self) yield* f(x); }); }
  reduce<A>(f: (a: A, x: T) => A, seed: A): A { let a = seed; for (const x of this) a = f(a, x); return a; }
  toArray(): T[] { return [...this]; }
}
function* noisy(): Generator<number> { try { yield 1; yield 2; yield 3; } finally { console.log("released"); } }
console.log(Seq.iterate(1, x => x * 2).filter(x => x > 4).map((x, i) => `${i}:${x}`).take(3).toArray().join());
console.log(Seq.from(noisy()).zip(["a", "b"]).toArray().map(([a, b]) => a + b).join());
console.log(Seq.of(1, 2, 3, 4, 5).chunk(2).toArray().map(c => c.join("+")).join(), Seq.from(new Set(["x", "y"])).flatMap(x => [x, x]).toArray().join(""));
console.log(Seq.of<number | undefined>(1, undefined).toArray().length, Seq.of(1, 2).reduce((a, x) => a + x, ""), new Map(Seq.of("k").zip([1])).get("k"));
const s = Seq.of(1, 2); console.log([...s, ...s].join(), Math.max(...s)); const [p, ...q] = s; console.log(p, q.join());
//= 0:8,1:16,2:32
//= released
//= 1a,2b
//= 1+2,3+4,5 xxyy
//= 2 12 1
//= 1,2,1,2 2
//= 1 2

//# if (it.return) closes a generator and passes over an iterator without one
function close(it: Iterator<number>): void { if (it.return) it.return(); }
function* g(): Generator<number> { try { yield 1; } finally { console.log("fin"); } } const x = g(); x.next(); close(x); close([1][Symbol.iterator]()); close(new Map([[1, 2]]).keys());
//= fin

//# it.return compared with undefined
function close(it: Iterator<number>): string { if (it.return !== undefined) { it.return(); return "closed"; } return "none"; }
console.log(close([1][Symbol.iterator]()), close({ next: () => ({ done: true, value: 1 }), return: () => { console.log("r"); return { done: true, value: 2 }; } }), close({ next: () => ({ done: true, value: 1 }) }));
//= r
//= none closed none

//# every test of whether an Iterator has return or throw
function t(it: Iterator<string>): string { return [!it.return, !!it.return, it.return === undefined, it.return == null, undefined !== it.return, typeof it.return === "function", typeof it.throw !== "undefined", (it.return) ? 1 : 2, it.throw != null].join(); }
function* g(): Generator<string> { yield ""; } console.log(t(g()), t(["a"][Symbol.iterator]()), t({ next() { return { done: true, value: undefined }; }, throw() { return { done: true, value: undefined }; } }));
//= false,true,false,false,true,true,true,1,true true,false,true,true,false,false,false,2,false true,false,true,true,false,false,true,2,true

//# level 3 it.return beside another condition, before a call and in a loop
function c(it: Iterator<number>, stop: boolean): void { it.return && it.return(); if (stop && it.return) it.return(); if (stop || it.return) console.log("x"); while (!it.return) { console.log("w"); break; } const has = !!it.return && stop; console.log(has); }
function* g(): Generator<number> { try { yield 1; } finally { console.log("fin"); } } const x = g(); x.next(); c(x, true); c([1][Symbol.iterator](), false);
//= fin
//= x
//= true
//= w
//= false

//# alone a zip that closes its iterators in finally where they have return
class Z<T, U> { constructor(private a: Iterable<T>, private b: Iterable<U>) {} *[Symbol.iterator](): Iterator<[T, U]> { const x = this.a[Symbol.iterator](), y = this.b[Symbol.iterator](); try { for (;;) { const p = x.next(), q = y.next(); if (p.done === true || q.done === true) return; yield [p.value, q.value]; } } finally { if (x.return) x.return(); if (y.return !== undefined) y.return(undefined); } } }
function* g(): Generator<number> { try { yield 1; yield 2; yield 3; } finally { console.log("fin"); } } for (const [a, b] of new Z(g(), ["a"])) console.log(a, b); for (const [a, b] of new Z(["q", "r"], g())) { console.log(a, b); break; }
//= 1 a
//= fin
//= q 1
//= fin

//# it?.return of an iterator that may be absent
const g = function* () { yield 1; }; function t(it?: Iterator<number>): string { return [it?.return === undefined, typeof it?.return === "function", it?.return ? 1 : 2].join(); } console.log(t(), t(g()), t([1].values()));
//= true,false,2 false,true,1 true,false,2

//# alone A detached return method needs its iterator
function c(it: Iterator<number>): void { const r = it.return; console.log(r === undefined); } c([1].values());
//! Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.

//# an Iterable whose [Symbol.iterator] is a property that holds a function
function range(n: number): Iterable<number> { return { [Symbol.iterator]: function* () { for (let i = 0; i < n; i++) yield i; } }; } console.log([...range(3)].join(), Math.max(...range(4)));
//= 0,1,2 3

//# the same of [Symbol.asyncIterator]
const mk = (n: number): AsyncIterable<number> => ({ [Symbol.asyncIterator]: async function* () { yield n; } }); await (async () => { for await (const x of mk(2)) console.log(x); })();
//= 2

//# a [Symbol.iterator] property that is given a function
const start = (): Iterator<number> => [5][Symbol.iterator](); const o: Iterable<number> = { [Symbol.iterator]: start }; for (const x of o) console.log(x);
//= 5

//# alone a class whose [Symbol.iterator] is a field
class L { items = [1, 2]; [Symbol.iterator] = () => this.items[Symbol.iterator](); } console.log([...new L()].join()); const i: Iterable<number> = new L(); for (const x of i) console.log(x);
//= 1,2
//= 1
//= 2

//# a [Symbol.iterator] function that reads this
const o = { from: 1, to: 3, [Symbol.iterator]: function () { let i = this.from; const to = this.to; return { next: () => i <= to ? { value: i++, done: false as const } : { value: undefined, done: true as const } }; } }; for (const x of o) console.log(x);
//= 1
//= 2
//= 3

//# a [Symbol.iterator] property is evaluated once
let n = 0; const mk = () => { n++; console.log("made"); return function* () { yield n; }; }; const o = { [Symbol.iterator]: mk() }; console.log([...o].join(), [...o].join(), n);
//= made
//= 1 1 1

//# alone a generic class whose [Symbol.iterator] is a field, iterated in the class, through a subclass and as an Iterable
class W<T> { constructor(private xs: T[]) {} [Symbol.iterator] = (): Iterator<T> => this.xs[Symbol.iterator](); map<U>(f: (x: T) => U): U[] { const out: U[] = []; for (const x of this) out.push(f(x)); return out; } } console.log(new W([1, 2]).map(x => `<${x}>`).join(), [...new W([true])].length); class V extends W<number> {} console.log([...new V([7])].join()); const i: Iterable<string> = new W(["i"]); console.log([...i].join());
//= <1>,<2> 1
//= 7
//= i

//# level 3 alone a generic iterator whose next, return and [Symbol.iterator] are fields
class C<T> { i = 0; constructor(private xs: T[]) {} next = (): IteratorResult<T> => this.i < this.xs.length ? { done: false, value: this.xs[this.i++]! } : { done: true, value: undefined }; return = (): IteratorResult<T> => { console.log("ret"); return { done: true, value: undefined }; }; [Symbol.iterator] = (): C<T> => this; } for (const x of new C([1, 2])) console.log(x); for (const x of new C(["a", "b"])) { console.log(x); break; } console.log([...new C([3])].join());
//= 1
//= 2
//= a
//= ret
//= 3

//# level 3 an object with a [Symbol.iterator] property is read as it is at each time
type Q = { q: number[]; [Symbol.iterator](): Iterator<number> }; const mk = (): Q => { const q = [3]; return { q, [Symbol.iterator]: () => q[Symbol.iterator]() }; }; const z = mk(); z.q.push(4); console.log([...z].join(), new Set(z).size, Array.from(z, x => x + 1).join()); const [f] = z; console.log(f);
//= 3,4 2 4,5
//= 3

//# a library whose objects have a [Symbol.iterator] property
import { range, L, sum } from "Lib/lib.ts";
console.log([...range(3)].join(), [...new L()].join(), sum(range(4)), sum(new L()), sum({ [Symbol.iterator]: () => [9][Symbol.iterator]() })); for (const x of new L()) { console.log(x); break; } class M extends L {} console.log([...new M()].join());
//@ Lib/lib.ts
export const range = (n: number): Iterable<number> => ({ [Symbol.iterator]: function* () { for (let i = 0; i < n; i++) yield i; } });
export class L implements Iterable<number> { items = [1, 2]; [Symbol.iterator] = (): Iterator<number> => this.items[Symbol.iterator](); }
export function sum(xs: Iterable<number>): number { let t = 0; for (const x of xs) t += x; return t; }
//= 0,1,2 1,2 6 3 9
//= 1
//= 1,2

//# alone An ordinary symbol-keyed property need not be callable
const o = { [Symbol.iterator]: 5 }; console.log(o[Symbol.iterator]);
//= 5

//# a library's generic functions over Iterable<T>, at unions, absent items, objects and functions
import { last, first, all, pairs, W, it, uniq } from "Lib/lib.ts";
type U = string | number; class P { constructor(readonly n: number) {} }
const mixed: U[] = [1, "a"]; console.log(last(mixed), last<U>(new Set<U>([1])), last([undefined, 1]), last([1, undefined]), last([null, "x"])); console.log(last([new P(3)])?.n, last([[1, 2]])?.length, last([{ a: 1 }])?.a, last(new Map([["k", 1]]))?.[1], last([true, false]), last(["a" as const]));
console.log(first([1].values()), first([new P(1)].values())?.n, first(mixed[Symbol.iterator]())); for (const x of all(mixed)) console.log(x); for (const x of all([1, undefined])) console.log(x); console.log([...pairs([1], "a")].map(([a, b]) => a + b).join());
const w = new W(mixed); console.log([...w].length, w.size()); console.log(it([1, 2]).next().value, uniq([1, 1, "a"]).length, last([() => 5])?.());
//@ Lib/lib.ts
export function last<T>(items: Iterable<T>): T | undefined { let found: T | undefined; for (const item of items) found = item; return found; }
export function first<T>(it: Iterator<T>): T | undefined { const s = it.next(); return s.done === true ? undefined : s.value; }
export function all<T>(xs: Iterable<T>): Iterable<T> { return [...xs]; }
export function* pairs<A, B>(a: Iterable<A>, b: B): Generator<[A, B]> { for (const x of a) yield [x, b]; }
export class W<T> { constructor(private readonly xs: Iterable<T>) {} [Symbol.iterator](): Iterator<T> { return this.xs[Symbol.iterator](); } size(): number { return [...this.xs].length; } }
export function it<T>(xs: Iterable<T>): Iterator<T> { return xs[Symbol.iterator](); }
export function uniq<T>(xs: Iterable<T>): T[] { return [...new Set(xs)]; }
//= a 1 1 undefined x
//= 3 2 1 1 false a
//= 1 1 1
//= 1
//= a
//= 1
//= undefined
//= 1a
//= 2 2
//= 1 2 5

//# the same over an AsyncIterable<T>
import { mapA, toA, Src } from "Lib/lib.ts";
async function* g(): AsyncGenerator<number> { yield 1; yield 2; } await (async () => { console.log((await toA(mapA(g(), async x => `${x}!`))).join()); for await (const x of new Src(["q"])) console.log(x); })();
//@ Lib/lib.ts
export async function* mapA<T, U>(xs: AsyncIterable<T>, f: (x: T) => Promise<U>): AsyncGenerator<U> { for await (const x of xs) yield await f(x); }
export async function toA<T>(xs: AsyncIterable<T>): Promise<T[]> { const out: T[] = []; for await (const x of xs) out.push(x); return out; }
export class Src<T> { constructor(readonly xs: T[]) {} async *[Symbol.asyncIterator](): AsyncIterator<T> { yield* this.xs; } }
//= 1!,2!
//= q

//# a library's generic function that gives the steps
import { steps } from "Lib/lib.ts";
for (const s of steps([1, "a"])) console.log(s.done === true ? "end" : s.value);
//@ Lib/lib.ts
export function steps<T>(xs: Iterable<T>): IteratorResult<T, undefined>[] { const it = xs[Symbol.iterator](); const out: IteratorResult<T, undefined>[] = []; for (;;) { const s = it.next(); if (s.done === true) { out.push({ done: true, value: undefined }); return out; } out.push({ done: false, value: s.value }); } }
//= 1
//= a
//= end

//# a library's generic class that holds an Iterator<T>
import { peek } from "Lib/lib.ts";
const p = peek([1, 2]); console.log(p.peek(), p.next(), p.next(), p.next());
//@ Lib/lib.ts
export class Peek<T> { private held: IteratorResult<T> | undefined; constructor(private readonly it: Iterator<T>) {} peek(): T | undefined { const h = this.held ??= this.it.next(); return h.done === true ? undefined : h.value; } next(): T | undefined { const h = this.held ?? this.it.next(); this.held = undefined; return h.done === true ? undefined : h.value; } }
export function peek<T>(xs: Iterable<T>): Peek<T> { return new Peek(xs[Symbol.iterator]()); }
//= 1 1 2 undefined

//# a library's class that is an Iterable<T>, holds one, and maps to another
import { Seq } from "Lib/lib.ts";
console.log([...new Seq([1]).map(x => x + 1)].join());
//@ Lib/lib.ts
export class Seq<T> implements Iterable<T> { constructor(private readonly src: Iterable<T>) {} *[Symbol.iterator](): Iterator<T> { yield* this.src; } map<U>(f: (x: T) => U): Seq<U> { return new Seq([...this.src].map(f)); } }
//= 2

//# a library's lazy sequence: map, filter, reduce, groupBy and enumerate
import { Lazy } from "Lib/lib.ts";
const l = new Lazy(() => [1, 2, 3, 4]).map(x => x * 2).filter(x => x > 2); console.log([...l].join(), [...l].length, l.reduce((a, b) => a + b, 0), l.groupBy(x => x > 5 ? "big" : "small").get("big")?.join()); for (const [i, x] of l.enumerate()) console.log(i, x);
//@ Lib/lib.ts
export class Lazy<T> implements Iterable<T> { constructor(private readonly start: () => Iterable<T>) {} [Symbol.iterator](): Iterator<T> { return this.start()[Symbol.iterator](); }
 map<U>(f: (x: T) => U): Lazy<U> { const s = this.start; return new Lazy(function* () { for (const x of s()) yield f(x); }); } filter(f: (x: T) => boolean): Lazy<T> { const s = this.start; return new Lazy(function* () { for (const x of s()) if (f(x)) yield x; }); }
 reduce<A>(f: (a: A, x: T) => A, seed: A): A { let a = seed; for (const x of this) a = f(a, x); return a; } groupBy<K>(f: (x: T) => K): Map<K, T[]> { const m = new Map<K, T[]>(); for (const x of this) { const k = f(x); const b = m.get(k); if (b) b.push(x); else m.set(k, [x]); } return m; } *enumerate(): Generator<[number, T]> { let i = 0; for (const x of this) yield [i++, x]; } }
//= 4,6,8 3 18 6,8
//= 0 4
//= 1 6
//= 2 8

//# a library's generator over an Iterable<T>
import { chunk } from "Lib/lib.ts";
console.log([...chunk([1, 2, 3], 2)].map(c => c.join("+")).join(), [...chunk("abc", 2)].length);
//@ Lib/lib.ts
export function* chunk<T>(xs: Iterable<T>, n: number): Generator<T[]> { let b: T[] = []; for (const x of xs) { b.push(x); if (b.length === n) { yield b; b = []; } } if (b.length > 0) yield b; }
//= 1+2,3 2

//# a library's zip closes both sources
import { zip } from "Lib/lib.ts";
function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } } for (const [a, b] of zip(g(), ["x"])) console.log(a + 1, b.length);
//@ Lib/lib.ts
export function* zip<A, B>(a: Iterable<A>, b: Iterable<B>): Generator<[A, B]> { const x = a[Symbol.iterator](), y = b[Symbol.iterator](); try { for (;;) { const p = x.next(), q = y.next(); if (p.done === true || q.done === true) return; yield [p.value, q.value]; } } finally { x.return?.(); y.return?.(); } }
//= 2 1
//= closed

//# a library's class zips with another Iterable
import { Seq } from "Lib/lib.ts";
console.log([...new Seq([1]).zip(["a"])].length);
//@ Lib/lib.ts
export class Seq<T> implements Iterable<T> { constructor(private readonly src: Iterable<T>) {} [Symbol.iterator](): Iterator<T> { return this.src[Symbol.iterator](); } zip<U>(o: Iterable<U>): Seq<[T, U]> { const it = o[Symbol.iterator](); const out: [T, U][] = []; for (const x of this) { const s = it.next(); if (s.done === true) break; out.push([x, s.value]); } return new Seq(out); } }
//= 1

//# level 3 alone a method of an extended class gives the class at T[], where no class overrides it
class Seq<T> { constructor(readonly src: T[]) {} chunk(n: number): Seq<T[]> { return new Seq([this.src]); } } class N extends Seq<number> {} console.log(new N([1]).chunk(1).src[0]!.length);
//= 1

//# alone A concrete override returns a sequence of chunks
class Seq<T> { constructor(readonly src: T[]) {} chunk(n: number): Seq<T[]> { return new Seq([this.src]); } } class N extends Seq<number> { override chunk(n: number): Seq<number[]> { return new Seq([this.src, this.src]); } } console.log(new N([1]).chunk(1).src.length);
//= 2

//# alone An array returned by an expanding accessor may be empty
class Seq<T> { constructor(readonly src: T[]) {} get all(): Seq<T[]> { return new Seq([this.src]); } } console.log(new Seq([1]).all.src[0]!.length);
//! An indexed read that assumes the position exists is not in Caldril at level 4. Use items.at(index) and handle undefined before reading the item.

//# a method of a library's class that gives the class at a Map of T is refused
//@ Lib/lib.ts
export class Seq<T> { constructor(readonly src: T[]) {} m(): Seq<Map<string, T>> { return new Seq([new Map<string, T>()]); } }
//! = Caldril cannot yet compile a type that keeps growing. Use one concrete type at the declaration and at this use, or convert the value explicitly.

//# a library method can return an instance with another type argument
import { Seq } from "Lib/lib.ts";
console.log(JSON.stringify(new Seq([1, 2]).w("label").src));
//@ Lib/lib.ts
export class Seq<T> { constructor(readonly src: T[]) {} w<U>(u: U): Seq<T[]> { return new Seq([this.src]); } }
//= [[1,2]]

//# level 3 such a method as a function beside the class
import { Seq, chunk } from "Lib/lib.ts";
console.log(chunk(new Seq(["a"]), 2).src[0]!.length);
//@ Lib/lib.ts
export class Seq<T> { constructor(readonly src: T[]) {} }
export function chunk<T>(s: Seq<T>, n: number): Seq<T[]> { return new Seq([s.src]); }
//= 1

//# alone a method that gives its class at its own type parameter
class Seq<T> { constructor(readonly src: T[]) {} g(): Set<T> { return new Set(this.src); } get self(): Seq<T> { return this; } map<U>(f: (x: T) => U): Seq<U> { return new Seq(this.src.map(f)); } } class N extends Seq<number> {} console.log(new N([1]).self.map(x => [x]).src.length);
//= 1

//# two libraries whose classes have a [Symbol.iterator] method
import { A } from "La/lib.ts";
import { B } from "Lb/lib.ts";
console.log([...new A(), ...new B()].join());
//@ La/lib.ts
export class A { *[Symbol.iterator](): Iterator<number> { yield 1; } }
//@ Lb/lib.ts
export class B { *[Symbol.iterator](): Iterator<number> { yield 2; } }
//= 1,2

//# alone an async generator as an AsyncIterator<T>, its return and its end
async function* g(): AsyncGenerator<number> { try { yield 1; yield 2; } finally { console.log("fin"); } } const it: AsyncIterator<number> = g();
async function main() { console.log((await it.next()).value, (await it.next()).value, (await it.next()).done); const j: AsyncIterator<number> = g(); await j.next(); if (j.return) await j.return(); console.log((await j.next()).done); await j.return?.(); }
await main();
//= fin
//= 1 2 true
//= fin
//= true

//# alone a [Symbol.asyncIterator] method that gives an async generator as an AsyncIterator<T>
async function* g(): AsyncGenerator<string> { yield "a"; yield "b"; } class C { [Symbol.asyncIterator](): AsyncIterator<string> { return g(); } } class D<T> { constructor(private xs: T[]) {} [Symbol.asyncIterator](): AsyncIterator<T> { return this.run(); } private async *run(): AsyncGenerator<T> { for (const x of this.xs) yield x; } }
async function main() { for await (const x of new C()) console.log(x); for await (const x of new D([1, 2])) { console.log(x); break; } const o = { [Symbol.asyncIterator]: () => g() }; for await (const x of o) console.log(x); const ai: AsyncIterable<string> = new C(); for await (const x of ai) console.log(x); } await main();
//= a
//= b
//= 1
//= a
//= b
//= a
//= b

//# level 3 alone an async generator as an AsyncIterator<T> of a wider item, and its error
async function* g(): AsyncGenerator<number> { yield 1; throw new Error("bad"); } function pull(it: AsyncIterator<number | string>): Promise<IteratorResult<number | string>> { return it.next(); }
async function main() { const it = g(); console.log((await pull(it)).value); try { await pull(it); } catch (e) { console.log((e as Error).message); } console.log((await pull(it)).done); } await main();
//= 1
//= bad
//= true

//# level 3 alone a class of pages, whose iterator is a private async generator
class Src implements AsyncIterable<number> { constructor(private n: number) {} [Symbol.asyncIterator](): AsyncIterator<number> { return this.pages(); } private async *pages(): AsyncGenerator<number, void, unknown> { for (let i = 0; i < this.n; i++) yield i; } }
async function main() { let t = 0; for await (const x of new Src(4)) t += x; console.log(t); const m = new Map<string, AsyncIterator<number>>(); const it = new Src(2)[Symbol.asyncIterator](); m.set("a", it); console.log((await m.get("a")!.next()).value); } await main();
//= 6
//= 0

//# level 3 alone an async generator that may be absent, as an AsyncIterator<T> that may be
async function* g(): AsyncGenerator<number> { yield 1; } function f(): AsyncIterator<number> | undefined { return g(); } let a: AsyncGenerator<number> | undefined = g(); const b: AsyncIterator<number> | undefined = a; async function main() { console.log((await f()!.next()).value, (await b!.next()).value); } await main();
//= 1 1

//# the entries of an array that never holds anything
for (const [i, x] of [].entries()) console.log(i, x);
console.log([...[].entries()].length);
console.log(Array.from([].entries()).length);
const e = [].entries(); console.log(e.next().done);
//= 0
//= 0
//= true
