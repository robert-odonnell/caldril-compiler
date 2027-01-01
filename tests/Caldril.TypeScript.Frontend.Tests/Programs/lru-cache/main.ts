import { LRUCache, memoize } from "./cache.ts";

const evicted: string[] = [];
const cache = new LRUCache<string, number>(3, (key, value) => evicted.push(`${key}=${value}`));
cache.set("a", 1);
cache.set("b", 2);
cache.set("c", 3);
console.log(`keys (newest first): ${cache.keys().join(" ")}`);
console.log(`get a: ${cache.get("a")}`);
cache.set("d", 4);
console.log(`after d: ${cache.keys().join(" ")}, evicted ${evicted.join(", ")}`);
console.log(`get b: ${cache.get("b")}`);
cache.set("c", 30);
cache.set("e", 5);
console.log(`after c=30, e: ${cache.keys().join(" ")}, evicted ${evicted.join(", ")}`);
console.log(`delete d: ${cache.delete("d")}, delete z: ${cache.delete("z")}`);
console.log(`size ${cache.size}, has c ${cache.has("c")}, has a ${cache.has("a")}`);
console.log(`stats: ${cache.stats.hits} hits, ${cache.stats.misses} misses, ${cache.stats.evictions} evictions`);

let calls = 0;
const slowSquare = (n: number): number => {
  calls++;
  return n * n;
};
const squareCache = new LRUCache<number, number>(4);
const square = memoize(slowSquare, squareCache);
const inputs = [1, 2, 3, 1, 2, 4, 5, 1, 6, 2, 3, 3];
const results = inputs.map((n) => square(n));
console.log(`squares: ${results.join(" ")}`);
console.log(`underlying calls: ${calls} for ${inputs.length} lookups`);
console.log(`cache keys: ${squareCache.keys().join(" ")}`);
const { hits, misses, evictions } = squareCache.stats;
console.log(`hit rate: ${Math.round((hits / (hits + misses)) * 100)}% (${evictions} evictions)`);

const fibCache = new LRUCache<number, number>(100);
function fib(n: number): number {
  if (n < 2) {
    return n;
  }
  const known = fibCache.get(n);
  if (known !== undefined) {
    return known;
  }
  const value = fib(n - 1) + fib(n - 2);
  fibCache.set(n, value);
  return value;
}
console.log(`fib(80) = ${fib(80)} with ${fibCache.size} cached values`);

try {
  new LRUCache<string, string>(0);
} catch (e) {
  if (e instanceof RangeError) {
    console.log(`refused: ${e.message}`);
  }
}
