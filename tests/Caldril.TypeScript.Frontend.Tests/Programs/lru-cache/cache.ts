class Entry<K, V> {
  prev: Entry<K, V> | null = null;
  next: Entry<K, V> | null = null;

  constructor(
    readonly key: K,
    public value: V,
  ) {}
}

export interface CacheStats {
  hits: number;
  misses: number;
  evictions: number;
}

export class LRUCache<K, V> {
  private readonly entries = new Map<K, Entry<K, V>>();
  private newest: Entry<K, V> | null = null;
  private oldest: Entry<K, V> | null = null;
  readonly stats: CacheStats = { hits: 0, misses: 0, evictions: 0 };

  constructor(
    private readonly capacity: number,
    private readonly onEvict?: (key: K, value: V) => void,
  ) {
    if (capacity < 1) {
      throw new RangeError(`capacity must be at least 1, got ${capacity}`);
    }
  }

  get size(): number {
    return this.entries.size;
  }

  get(key: K): V | undefined {
    const entry = this.entries.get(key);
    if (entry === undefined) {
      this.stats.misses++;
      return undefined;
    }
    this.stats.hits++;
    this.moveToFront(entry);
    return entry.value;
  }

  has(key: K): boolean {
    return this.entries.has(key);
  }

  set(key: K, value: V): void {
    const existing = this.entries.get(key);
    if (existing !== undefined) {
      existing.value = value;
      this.moveToFront(existing);
      return;
    }
    const entry = new Entry(key, value);
    this.entries.set(key, entry);
    this.attachFront(entry);
    if (this.entries.size > this.capacity) {
      this.evictOldest();
    }
  }

  delete(key: K): boolean {
    const entry = this.entries.get(key);
    if (entry === undefined) {
      return false;
    }
    this.detach(entry);
    this.entries.delete(key);
    return true;
  }

  keys(): K[] {
    const keys: K[] = [];
    for (let entry = this.newest; entry !== null; entry = entry.next) {
      keys.push(entry.key);
    }
    return keys;
  }

  private evictOldest(): void {
    const victim = this.oldest;
    if (victim === null) {
      return;
    }
    this.detach(victim);
    this.entries.delete(victim.key);
    this.stats.evictions++;
    this.onEvict?.(victim.key, victim.value);
  }

  private moveToFront(entry: Entry<K, V>): void {
    if (entry === this.newest) {
      return;
    }
    this.detach(entry);
    this.attachFront(entry);
  }

  private attachFront(entry: Entry<K, V>): void {
    entry.prev = null;
    entry.next = this.newest;
    if (this.newest !== null) {
      this.newest.prev = entry;
    }
    this.newest = entry;
    if (this.oldest === null) {
      this.oldest = entry;
    }
  }

  private detach(entry: Entry<K, V>): void {
    if (entry.prev !== null) {
      entry.prev.next = entry.next;
    } else {
      this.newest = entry.next;
    }
    if (entry.next !== null) {
      entry.next.prev = entry.prev;
    } else {
      this.oldest = entry.prev;
    }
    entry.prev = null;
    entry.next = null;
  }
}

export function memoize<A, R>(fn: (arg: A) => R, cache: LRUCache<A, R>): (arg: A) => R {
  return (arg: A): R => {
    const cached = cache.get(arg);
    if (cached !== undefined) {
      return cached;
    }
    const result = fn(arg);
    cache.set(arg, result);
    return result;
  };
}
