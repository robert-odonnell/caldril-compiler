// When the function of a call is read, and what else has to be done before the next thing runs. A member that is read can
// be an accessor, so that reading it is a step like a call.
interface Block { type: string; data: number }
type Handlers = Record<string, (n: number) => number>;
export const keyed = (handlers: Handlers, block: Block) => handlers[block.type](block.data);
export const named = (handlers: { a(n: number): number }, block: Block) => handlers.a(block.data);

const handlers: Handlers = { get a() { handlers.b = n => n + 1; return (n: number) => n; } };
const block = { type: "a", get data() { handlers.a = n => n * 2; return 1; } };
export const swapped = keyed(handlers, block);

class Queue { #all: number[] = []; add(n: number) { this.#all.push(n); return this; } get size() { return this.#all.length; } }
export const known = (queue: Queue, block: Block) => queue.add(1).add(block.data).add(queue.size);
export const library = (all: number[], block: Block) => { all.push(1); all.push(block.data); return Math.max(block.data, 1); };
export const silent = (o: { f(a: object, b: number[], c: () => void): void }, n: number) => o.f({ n, m: -1 }, [n, 2], () => o.f({}, [], () => {}));
export const maybe = (o: { f?(n: number): void } | undefined, block: Block) => { o?.f?.(block.data); o?.f!(block.data); };
export const tagged = (o: { css(t: TemplateStringsArray, n: number): string; [key: string]: unknown }, block: Block) => [o.css`a${block.data}`, o["css"]`b${1}`];
class Loud extends Queue { override add(n: number) { return super.add(n), super.add(this.size); } }
export const loud = new Loud();

// A spread takes what there is then, and so does a text.
export const copies = (a: object, b: object, block: Block) => [{ ...a, ...b }, { ...a, n: block.data, ...b, m: 1 }];
export const lists = (a: number[], block: Block) => [[...a, 1, ...a], [...a, block.data], Math.min(...a, block.data), Math.min(...a)];
export const texts = (o: object, n: number, block: Block) => [`${o}${block.data}`, `${n}${block.data}`, `${block.data}${o}`];

// A key is worked out once, and one whose text its type gives still runs what it runs.
const same = <T extends string>(text: T) => text;
export const keys = (o: Record<string, number>, k: any) => { o[k] += 1; const { [same("a")]: a, [k]: b } = o; return { [same("b")]: a, [k]: b }; };
export class Keyed { static [same("c")]() {} }

// What the program says of a type is not there when it runs: the function still has its object as `this`.
interface Sure { f?(n: number): number; g(n: number): number; readonly k: { m(n: number): number } | undefined }
export const sure = (o: Sure, block: Block) => o.f!(block.data) + (o.g as (n: number) => number)(block.data);
export const ended = (o: Sure | undefined, block: Block) => [(o?.g)!(block.data), o?.k!.m(block.data), o?.f!(block.data)];
class Sized { #n = 1; get size() { return this.#n; } set size(n: number) { this.#n = n; } get [Symbol.toStringTag]() { return "Sized"; } }
export const sized = (s: Sized) => { s["size"] = 2; s["size"]++; return [s["size"], s[Symbol.toStringTag]]; };

// A class or a function goes by its name only where nothing has to run to reach it.
namespace Parts { export class Wheel { size = 1; } export function turn(n: number) { return n; } export enum Side { Left } }
const parts = () => Parts;
export const reached = (block: Block) => [new Parts.Wheel(), new (parts().Wheel)(), Parts.turn(block.data), parts().turn(block.data), parts().Side.Left];
export class Rim extends parts().Wheel {}
export const kept = () => { const inside = { Parts }; const held = Parts; return [held.Side.Left, new inside.Parts.Wheel(), held.turn(1)]; };
// A namespace laid over an enum, a function or a class adds names to it, and what it had stays a member.
enum Way { Up = 1, Down } namespace Way { export function of(n: number): Way { return n > 0 ? Way.Up : Way.Down; } export namespace far { export const off = 9; export function away(n: number) { return n; } } }
function box(n: number) { return n; } namespace box { export let made = 0; export function lid(n: number) { return n; } }
class Tin { static size = 1; static of() { return new Tin(); } } namespace Tin { export const lids = 2; }
export const laid = (block: Block) => { box.made = 3; return [Way.of(block.data), Way.far.away(block.data), Way.far.off, Way.Up.toFixed(block.data), box.lid(block.data), box.made, box.call(null, block.data), Tin.size, Tin.lids, Tin.of()]; };
// The type gives the text of the key, and a variable has to be read to reach it. A text that a test has shown is one already.
declare const words: typeof Way;
export const reads = (block: Block, any: any) => ({ [words.Up]: 1, [Way.Down]: block.data, text: typeof any === "string" ? `${any}${block.data}` : `${any}${block.data}` });

// An empty type can hold a primitive. An empty literal cannot.
export function asObject(x: {}): object { return x; }
export const fresh: object = {};
