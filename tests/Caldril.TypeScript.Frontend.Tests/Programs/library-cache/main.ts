import { LRUCache, dedupe, memoize } from "./cache";

const log: string[] = [];
const cache = new LRUCache<string, number>({ max: 3, onEvict: (key, value, reason) => log.push(`${key}=${value} ${reason}`) });
cache.set("a", 1).set("b", 2).set("c", 3);
cache.get("a");
cache.set("d", 4);
console.log([...cache.keys()].join(" "), cache.size, cache.has("b"), cache.get("b"));
cache.set("a", 10);
console.log(JSON.stringify([...cache]), cache.stats.hits, cache.stats.misses, cache.stats.evictions);
cache.delete("c");
console.log(log.join("; "), cache.peek("zzz") ?? "nothing");

let clock = 1000;
const pages = new LRUCache<string, string>({ max: 20, sizeOf: (text) => text.length, ttl: 50, now: () => clock });
pages.set("/", "home page").set("/about", "about us");
clock += 30;
pages.set("/news", "nothing new", 500);
console.log(pages.used, [...pages.keys()].join(" "));
clock += 30;
console.log(pages.get("/about"), pages.get("/news"), pages.used, pages.stats.evictions);
pages.set("/big", "x".repeat(21));
console.log(pages.has("/big"), pages.getOrSet("/k", (key) => key.toUpperCase()), pages.getOrSet("/k", () => "never"));

let calls = 0;
interface Dimensions { width: number; height: number; unit?: string }
const area = memoize(({ width, height, unit = "cm" }: Dimensions) => {
  calls++;
  return `${width * height} ${unit}²`;
}, { max: 2, key: ({ width, height, unit = "" }: Dimensions): string => `${width}x${height} ${unit}` });
console.log(area.call({ width: 2, height: 3 }), area.call({ width: 2, height: 3 }), area.call({ width: 2, height: 3, unit: "m" }), calls);
console.log(area.forget({ width: 2, height: 3 }), area.forget({ width: 9, height: 9 }), area.call({ width: 2, height: 3 }), calls, area.cache.size);

const fib: (n: number) => bigint = memoize((n: number): bigint => (n < 2 ? BigInt(n) : fib(n - 1) + fib(n - 2)), { key: (n) => String(n) }).call;
console.log(fib(90));

interface Search { list: readonly string[]; word: string }
const find = memoize(({ list, word }: Search) => list.indexOf(word), {
  key: ({ list, word }: Search) => `${list.length}:${word}`,
  cacheIf: (index) => index >= 0,
});
console.log(find.call({ list: ["x", "y"], word: "y" }), find.call({ list: ["x", "y"], word: "z" }), find.cache.size);

let loads = 0;
const load = dedupe(async (id: number) => {
  loads++;
  await Promise.resolve();
  if (id < 0) throw new Error(`bad id ${id}`);
  return { id, name: `user ${id}` };
}, (id) => `${id}`);
const [first, second, other] = await Promise.all([load(1), load(1), load(2)]);
console.log(first === second, other.name, loads);
await load(1);
console.log(loads, await load(-1).catch((error: unknown) => String(error)));

try {
  new LRUCache({ max: 0 });
} catch (error) {
  console.log(String(error));
}
