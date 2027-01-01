//# A delay(value) helper with an unknown value
function delay(value: unknown, ms: number): Promise<unknown> {
  return new Promise<unknown>((resolve) => { setTimeout(() => resolve(value), ms); });
}
console.log(await delay("a", 1) === "a", await delay(Promise.resolve(3), 1) === 3);
//= true true

//# new Promise with an executor from a parameter
type Start<T> = (resolve: (value: T) => void, reject: (error: Error) => void) => void;
function attempt(start: Start<number>): Promise<number> {
  return new Promise<number>(start);
}
console.log(await attempt((resolve) => resolve(4)));
console.log(await attempt((_, reject) => reject(new Error("no"))).catch(() => -1));
//= 4
//= -1

//# resolve with an object known by its interface
interface User { readonly name: string }
function later(user: User): Promise<User> {
  return new Promise<User>((resolve) => { setTimeout(() => resolve(user), 1); });
}
const user = await later({ name: "Ann" });
console.log(user.name);
//= Ann

//# Promise.resolve of string or Promise<number>
function load(cached: boolean): string | Promise<number> {
  return cached ? "cached" : Promise.resolve(7);
}
const [a, b] = [await Promise.resolve(load(true)), await Promise.resolve(load(false))];
console.log(a, b);
//= cached 7

//# await of an interface value or its promise
interface Config { readonly port: number }
async function start(config: Config | Promise<Config>): Promise<string> {
  const ready = await config;
  return `port ${ready.port}`;
}
console.log(await start({ port: 80 }), await start(Promise.resolve({ port: 81 })));
//= port 80 port 81

//# Promise.all of a mix of values and promises
const cache = new Map([[1, "one"]]);
function name(id: number): string | Promise<string> {
  return cache.get(id) ?? Promise.resolve(`#${id}`);
}
const jobs: (string | Promise<string>)[] = [1, 2, 3].map((id) => name(id));
console.log((await Promise.all(jobs)).join(" "));
//= one #2 #3

//# then with ?. on an optional promise
let pending: Promise<number> | undefined;
const seen: number[] = [];
pending?.then((value) => { seen.push(value); });
pending = Promise.resolve(5);
await pending?.then((value) => { seen.push(value); });
console.log(seen.join(" "), pending !== undefined);
//= 5 true

//# A union of two promise types
function find(byId: boolean): Promise<number> | Promise<string> {
  return byId ? Promise.resolve(7) : Promise.resolve("Ann");
}
const id = await find(true);
const name = await find(false);
console.log(id, name);
//= 7 Ann

//# await of a union with an open interface
interface Page { readonly title: string }
interface Draft { readonly text: string }
async function show(source: Promise<Page> | Draft): Promise<string> {
  const value = await source;
  return "title" in value ? value.title : value.text;
}
console.log(await show(Promise.resolve({ title: "Home" })), await show({ text: "draft" }));
//= Home draft

//# Promise.allSettled of ready values and promises
const cache = new Map([["size", "large"]]);
function load(name: string): string | Promise<number> {
  return cache.get(name) ?? Promise.resolve(name.length);
}
const results = await Promise.allSettled(["size", "colour"].map((name) => load(name)));
console.log(results.map((result) => result.status === "fulfilled" ? `${result.value}` : "failed").join(" "));
//= large 6

//# Promise.allSettled of a tuple variable
const jobs: [Promise<number>, Promise<string>] = [Promise.resolve(1), Promise.reject(new Error("no name"))];
const [count, name] = await Promise.allSettled(jobs);
console.log(count.status === "fulfilled" ? count.value + 1 : 0, name.status);
//= 2 rejected

//# Promise.race with an object known by its interface
interface Config { readonly port: number }
function first(fallback: Config, slow: Promise<Config>): Promise<Config> {
  return Promise.race([slow, fallback]);
}
const never = new Promise<Config>(() => {});
console.log((await first({ port: 80 }, never)).port);
//= 80

//# Promise.race and allSettled over a generator
function* requests(): Generator<Promise<number>> {
  for (const n of [1, 2, 3]) yield n === 2 ? Promise.reject(new Error("no")) : Promise.resolve(n);
}
const results = await Promise.allSettled(requests());
console.log(results.map((result) => result.status).join(" "));
//= fulfilled rejected fulfilled

//# Promise.race of T[] in generic code
async function settleAll<T>(values: T[]): Promise<number> {
  const results = await Promise.allSettled(values);
  return results.filter((result) => result.status === "fulfilled").length;
}
console.log(await settleAll([1, 2]), await settleAll([Promise.resolve("a")]));
//= 2 1

//# Awaited<T> in a generic function
async function twice<T>(load: () => T): Promise<Awaited<T>[]> {
  const first = await load();
  const second = await load();
  return [first, second];
}
let n = 0;
console.log((await twice(() => Promise.resolve(++n))).join(" "), (await twice(() => "a")).join(" "));
//= 1 2 a a

//# A promise type for T in Promise<T> code
async function run<T>(task: () => T): Promise<T> {
  return task();
}
const value = await run(() => Promise.resolve(5));
console.log(value + 1);
//= 6

//# resolve of Promise<number or string> with Promise<number>
function load(): Promise<number> { return Promise.resolve(8); }
const result = await new Promise<number | string>((resolve) => {
  setTimeout(() => resolve("late"), 5);
  resolve(load());
});
console.log(result);
//= 8

//# resolve of Promise<Base> with Promise<Derived>
class Animal { constructor(readonly name: string) {} }
class Dog extends Animal {}
async function loadDog(): Promise<Dog> { return new Dog("Rex"); }
const animal = await new Promise<Animal>((resolve) => resolve(loadDog()));
console.log(animal.name);
//= Rex

//# A Promise<number> where Promise<number or string> is expected
function loadCount(): Promise<number> { return Promise.resolve(3); }
async function show(value: Promise<number | undefined>): Promise<string> {
  return `${(await value) ?? "none"}`;
}
const count = loadCount();
console.log(await show(count));
//= 3

//# A number[] for a promised wider readonly array
const sizes: number[] = [1, 2];
function cells(): Promise<readonly (number | string)[]> {
  return new Promise<readonly (number | string)[]>((resolve) => resolve(sizes));
}
console.log((await cells()).map((cell) => `[${cell}]`).join(""));
//= [1][2]

//# A Set returned where then<Iterable<T>> is written
const items = await Promise.resolve(3).then<Iterable<number>>((n) => new Set([n, n + 1, n]));
console.log([...items].join(" "));
//= 3 4
