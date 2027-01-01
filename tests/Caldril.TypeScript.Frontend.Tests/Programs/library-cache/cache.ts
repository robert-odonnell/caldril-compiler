export interface CacheStats {
  hits: number;
  misses: number;
  evictions: number;
}

export interface LRUCacheOptions<K, V> {
  /** The most the cache holds, as a sum of the sizes. */
  max: number;
  /** How much one entry counts for. By default each is 1. */
  sizeOf?: (value: V, key: K) => number;
  /** How long an entry lives, in milliseconds. */
  ttl?: number;
  /** The time in milliseconds. Without it no time passes. */
  now?: () => number;
  onEvict?: (key: K, value: V, reason: "size" | "expired" | "deleted") => void;
}

interface Node<K, V> {
  key: K;
  value: V;
  size: number;
  expires: number;
  prev: Node<K, V> | undefined;
  next: Node<K, V> | undefined;
}

/** A cache that drops the entry used least recently when it is full. */
export class LRUCache<K, V> implements Iterable<[K, V]> {
  private readonly nodes = new Map<K, Node<K, V>>();
  private head: Node<K, V> | undefined;
  private tail: Node<K, V> | undefined;
  private total = 0;
  private readonly counts: CacheStats = { hits: 0, misses: 0, evictions: 0 };
  private readonly sizeOf: (value: V, key: K) => number;
  private readonly now: () => number;

  constructor(private readonly options: LRUCacheOptions<K, V>) {
    if (!(options.max > 0)) throw new RangeError(`max must be positive, and is ${options.max}`);
    this.sizeOf = options.sizeOf ?? (() => 1);
    this.now = options.now ?? (() => 0);
  }

  get size(): number {
    return this.nodes.size;
  }

  get used(): number {
    return this.total;
  }

  get stats(): Readonly<CacheStats> {
    return { ...this.counts };
  }

  get(key: K): V | undefined {
    const node = this.live(key);
    if (node === undefined) {
      this.counts.misses++;
      return undefined;
    }
    this.counts.hits++;
    this.unlink(node);
    this.pushFront(node);
    return node.value;
  }

  peek(key: K): V | undefined {
    return this.live(key)?.value;
  }

  has(key: K): boolean {
    return this.live(key) !== undefined;
  }

  set(key: K, value: V, ttl = this.options.ttl): this {
    const old = this.nodes.get(key);
    if (old) this.remove(old);
    const size = this.sizeOf(value, key);
    if (size > this.options.max) return this;
    const node: Node<K, V> = {
      key, value, size, expires: ttl === undefined ? Infinity : this.now() + ttl, prev: undefined, next: undefined,
    };
    this.nodes.set(key, node);
    this.total += size;
    this.pushFront(node);
    while (this.total > this.options.max && this.tail) this.evict(this.tail, "size");
    return this;
  }

  getOrSet(key: K, make: (key: K) => V): V {
    const node = this.live(key);
    if (node !== undefined) {
      this.counts.hits++;
      this.unlink(node);
      this.pushFront(node);
      return node.value;
    }
    const value = make(key);
    this.set(key, value);
    return value;
  }

  delete(key: K): boolean {
    const node = this.nodes.get(key);
    if (!node) return false;
    this.evict(node, "deleted");
    return true;
  }

  clear(): void {
    for (const key of [...this.nodes.keys()]) this.delete(key);
  }

  /** From the most to the least recently used. */
  *entries(): IterableIterator<[K, V]> {
    for (let node = this.head; node; node = node.next) {
      if (node.expires > this.now()) yield [node.key, node.value];
    }
  }

  *keys(): IterableIterator<K> {
    for (const [key] of this) yield key;
  }

  [Symbol.iterator](): IterableIterator<[K, V]> {
    return this.entries();
  }

  private live(key: K): Node<K, V> | undefined {
    const node = this.nodes.get(key);
    if (node && node.expires <= this.now()) {
      this.evict(node, "expired");
      return undefined;
    }
    return node;
  }

  private evict(node: Node<K, V>, reason: "size" | "expired" | "deleted"): void {
    this.remove(node);
    if (reason !== "deleted") this.counts.evictions += 1;
    this.options.onEvict?.(node.key, node.value, reason);
  }

  private remove(node: Node<K, V>): void {
    this.nodes.delete(node.key);
    this.total -= node.size;
    this.unlink(node);
  }

  private pushFront(node: Node<K, V>): void {
    node.prev = undefined;
    node.next = this.head;
    if (this.head) this.head.prev = node;
    this.head = node;
    this.tail ??= node;
  }

  private unlink(node: Node<K, V>): void {
    if (node.prev) node.prev.next = node.next;
    else this.head = node.next;
    if (node.next) node.next.prev = node.prev;
    else this.tail = node.prev;
    node.prev = node.next = undefined;
  }
}

export interface MemoizeOptions<A, R> {
  max?: number;
  key: (args: A) => string;
  cacheIf?: (result: R) => boolean;
}

export interface Memoized<A, R> {
  readonly call: (args: A) => R;
  readonly cache: LRUCache<string, R>;
  readonly forget: (args: A) => boolean;
}

/** Remembers the results of a function by its arguments. */
export function memoize<A, R>(f: (args: A) => R, options: MemoizeOptions<A, R>): Memoized<A, R> {
  const { max = 100, key, cacheIf = (_: R) => true } = options;
  const cache = new LRUCache<string, R>({ max });
  const call = (args: A): R => {
    const k = key(args);
    if (cache.has(k)) return cache.get(k)!;
    const result = f(args);
    if (cacheIf(result)) cache.set(k, result);
    return result;
  };
  return { call, cache, forget: (args) => cache.delete(key(args)) };
}

/** Shares one call among all that ask for the same thing while it runs. */
export function dedupe<A, R>(f: (args: A) => Promise<R>, key: (args: A) => string): (args: A) => Promise<R> {
  const running = new Map<string, Promise<R>>();
  return (args) => {
    const k = key(args);
    const known = running.get(k);
    if (known) return known;
    const started = f(args).finally(() => running.delete(k));
    running.set(k, started);
    return started;
  };
}
