// A least-frequently-used cache with O(1) operations: every entry sits in the bucket
// of its use count, buckets are kept in insertion order, and eviction takes the
// oldest entry of the lowest bucket. A second cache adds ageing, so that entries
// that were popular long ago do not stay for ever.

interface Entry<K, V> {
  readonly key: K;
  value: V;
  uses: number;
}

interface CacheStatistics {
  hits: number;
  misses: number;
  evictions: number;
}

class LfuCache<K, V> {
  readonly capacity: number;
  protected readonly entries = new Map<K, Entry<K, V>>();
  // use count -> keys with that count, oldest first (a Set keeps insertion order)
  protected readonly buckets = new Map<number, Set<K>>();
  protected lowest = 0;
  readonly statistics: CacheStatistics = { hits: 0, misses: 0, evictions: 0 };
  private readonly onEvict: ((key: K, value: V, uses: number) => void) | undefined;

  constructor(capacity: number, onEvict?: (key: K, value: V, uses: number) => void) {
    if (!Number.isInteger(capacity) || capacity < 1) {
      throw new RangeError("capacity must be a positive integer");
    }
    this.capacity = capacity;
    this.onEvict = onEvict;
  }

  get size(): number {
    return this.entries.size;
  }

  has(key: K): boolean {
    return this.entries.has(key);
  }

  get(key: K): V | undefined {
    const entry = this.entries.get(key);
    if (entry === undefined) {
      this.statistics.misses++;
      return undefined;
    }
    this.statistics.hits++;
    this.touch(entry);
    return entry.value;
  }

  // Reads without counting a use.
  peek(key: K): V | undefined {
    return this.entries.get(key)?.value;
  }

  set(key: K, value: V): void {
    const existing = this.entries.get(key);
    if (existing !== undefined) {
      existing.value = value;
      this.touch(existing);
      return;
    }
    if (this.entries.size >= this.capacity) {
      this.evict();
    }
    const entry: Entry<K, V> = { key, value, uses: 1 };
    this.entries.set(key, entry);
    this.bucket(1).add(key);
    this.lowest = 1;
  }

  delete(key: K): boolean {
    const entry = this.entries.get(key);
    if (entry === undefined) {
      return false;
    }
    this.unlink(entry);
    this.entries.delete(key);
    return true;
  }

  getOrCompute(key: K, compute: (key: K) => V): V {
    const cached = this.get(key);
    if (cached !== undefined) {
      return cached;
    }
    const value = compute(key);
    this.set(key, value);
    return value;
  }

  usesOf(key: K): number {
    return this.entries.get(key)?.uses ?? 0;
  }

  // Keys from the next to be evicted to the last.
  keysByEvictionOrder(): K[] {
    const counts = Array.from(this.buckets.keys()).sort((a, b) => a - b);
    const keys: K[] = [];
    for (const count of counts) {
      for (const key of this.bucket(count)) {
        keys.push(key);
      }
    }
    return keys;
  }

  protected bucket(uses: number): Set<K> {
    let bucket = this.buckets.get(uses);
    if (bucket === undefined) {
      bucket = new Set<K>();
      this.buckets.set(uses, bucket);
    }
    return bucket;
  }

  protected unlink(entry: Entry<K, V>): void {
    const bucket = this.bucket(entry.uses);
    bucket.delete(entry.key);
    if (bucket.size === 0) {
      this.buckets.delete(entry.uses);
      if (this.lowest === entry.uses) {
        this.lowest = this.buckets.size === 0 ? 0 : Math.min(...this.buckets.keys());
      }
    }
  }

  protected touch(entry: Entry<K, V>): void {
    this.unlink(entry);
    entry.uses++;
    this.bucket(entry.uses).add(entry.key);
    if (this.lowest === 0 || entry.uses < this.lowest) {
      this.lowest = entry.uses;
    }
  }

  protected evict(): void {
    const bucket = this.buckets.get(this.lowest);
    if (bucket === undefined) {
      throw new Error("nothing to evict");
    }
    for (const key of bucket) {
      const entry = this.entries.get(key);
      if (entry !== undefined) {
        this.unlink(entry);
        this.entries.delete(key);
        this.statistics.evictions++;
        if (this.onEvict !== undefined) {
          this.onEvict(entry.key, entry.value, entry.uses);
        }
      }
      break;
    }
  }
}

// Halves every use count after `period` operations, so old popularity fades.
class AgeingLfuCache<K, V> extends LfuCache<K, V> {
  private readonly period: number;
  private operations = 0;
  ageings = 0;

  constructor(capacity: number, period: number) {
    super(capacity);
    this.period = period;
  }

  override get(key: K): V | undefined {
    this.tick();
    return super.get(key);
  }

  override set(key: K, value: V): void {
    this.tick();
    super.set(key, value);
  }

  private tick(): void {
    this.operations++;
    if (this.operations % this.period !== 0) {
      return;
    }
    this.ageings++;
    const order = this.keysByEvictionOrder();
    this.buckets.clear();
    this.lowest = 0;
    for (const key of order) {
      const entry = this.entries.get(key);
      if (entry === undefined) {
        continue;
      }
      entry.uses = Math.max(1, entry.uses >> 1);
      this.bucket(entry.uses).add(key);
      if (this.lowest === 0 || entry.uses < this.lowest) {
        this.lowest = entry.uses;
      }
    }
  }
}

function state<V>(cache: LfuCache<string, V>): string {
  return cache
    .keysByEvictionOrder()
    .map((key) => key + "x" + String(cache.usesOf(key)))
    .join(" ");
}

console.log("-- basic eviction");
const evicted: string[] = [];
const cache = new LfuCache<string, number>(3, (key, value, uses) => {
  evicted.push(key + "=" + String(value) + " after " + String(uses) + " use(s)");
});
cache.set("a", 1);
cache.set("b", 2);
cache.set("c", 3);
console.log("filled: " + state(cache));
cache.get("a");
cache.get("a");
cache.get("b");
console.log("after reads: " + state(cache));
cache.set("d", 4);
console.log("after adding d: " + state(cache) + " | evicted " + evicted.join("; "));
cache.set("e", 5);
console.log("after adding e: " + state(cache) + " | evicted " + evicted.join("; "));
console.log("get c: " + String(cache.get("c")) + ", get b: " + String(cache.get("b")) + ", peek a: " + String(cache.peek("a")));
console.log("after peeking: " + state(cache));

console.log("-- ties go to the oldest entry of the lowest count");
const ties = new LfuCache<string, string>(3);
ties.set("x", "1");
ties.set("y", "2");
ties.set("z", "3");
ties.get("x");
ties.get("y");
ties.get("z");
ties.get("x");
console.log(state(ties));
ties.set("w", "4");
console.log(state(ties));

console.log("-- updates and deletes");
cache.set("b", 20);
console.log("b updated: " + String(cache.peek("b")) + ", state " + state(cache));
console.log("delete e: " + String(cache.delete("e")) + ", delete e again: " + String(cache.delete("e")));
console.log("size " + String(cache.size) + " of " + String(cache.capacity) + ", state " + state(cache));
cache.set("f", 6);
cache.set("g", 7);
console.log("state " + state(cache) + " | evictions " + String(cache.statistics.evictions));
console.log("hits " + String(cache.statistics.hits) + ", misses " + String(cache.statistics.misses));

console.log("-- memoised function");
let computed = 0;
const squares = new LfuCache<number, number>(4);
const requests = [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5, 8, 9, 7, 9, 3, 2, 3, 8, 4, 6, 2, 6, 4, 3, 3];
let sum = 0;
for (const n of requests) {
  sum += squares.getOrCompute(n, (value) => {
    computed++;
    return value * value;
  });
}
console.log(
  String(requests.length) + " requests, " + String(computed) + " computed, sum " + String(sum) +
    ", hit rate " + ((squares.statistics.hits * 100) / requests.length).toFixed(1) + "%",
);
console.log("kept: " + squares.keysByEvictionOrder().map((k) => String(k) + "x" + String(squares.usesOf(k))).join(" "));

console.log("-- ageing");
function replay(target: LfuCache<string, number>): string {
  // "hot" is read often early on and never again; the later keys are each used twice.
  for (let i = 0; i < 12; i++) {
    target.set("hot", i);
  }
  const later = ["p", "q", "r", "s", "p", "q", "r", "s", "t", "t", "u", "u"];
  later.forEach((key, index) => {
    if (target.get(key) === undefined) {
      target.set(key, index);
    }
  });
  return state(target);
}
const plain = new LfuCache<string, number>(3);
const ageing = new AgeingLfuCache<string, number>(3, 6);
console.log("plain:  " + replay(plain) + " | evictions " + String(plain.statistics.evictions));
console.log("ageing: " + replay(ageing) + " | evictions " + String(ageing.statistics.evictions) + ", ageings " + String(ageing.ageings));

console.log("-- capacity");
const one = new LfuCache<string, number>(1);
one.set("only", 1);
one.get("only");
one.set("next", 2);
console.log("capacity one: " + state(one));
for (const bad of [0, -2, 1.5]) {
  try {
    new LfuCache<string, number>(bad);
    console.log("accepted " + String(bad));
  } catch (error) {
    console.log(String(bad) + ": " + (error instanceof RangeError ? error.message : "unexpected"));
  }
}
