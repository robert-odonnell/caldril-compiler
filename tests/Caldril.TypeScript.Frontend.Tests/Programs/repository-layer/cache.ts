import type { HasId, Page, Query, Repository } from "./repository.ts";

export interface CacheOptions {
  ttl: number;
  capacity?: number;
  now: () => number;
}

export type CacheStats = Record<"hits" | "misses" | "evictions" | "expired", number>;

interface Entry<T> {
  value: T;
  expires: number;
}

export class TtlCache<K, V> {
  readonly stats: CacheStats = { hits: 0, misses: 0, evictions: 0, expired: 0 };
  readonly #entries = new Map<K, Entry<V>>();
  readonly #options: Required<CacheOptions>;

  constructor(options: CacheOptions) {
    this.#options = { capacity: options.capacity ?? 100, ttl: options.ttl, now: options.now };
  }

  get size() {
    return this.#entries.size;
  }

  get(key: K): V | undefined {
    const entry = this.#entries.get(key);
    if (entry && entry.expires > this.#options.now()) {
      this.stats.hits++;
      this.#entries.delete(key);
      this.#entries.set(key, entry);
      return entry.value;
    }
    if (entry) {
      this.#entries.delete(key);
      this.stats.expired += 1;
    }
    this.stats.misses++;
    return undefined;
  }

  set(key: K, value: V): void {
    const { capacity, ttl, now } = this.#options;
    this.#entries.delete(key);
    if (this.#entries.size >= capacity) {
      for (const oldest of this.#entries.keys()) {
        this.#entries.delete(oldest);
        this.stats.evictions++;
        break;
      }
    }
    this.#entries.set(key, { value, expires: now() + ttl });
  }

  delete(key: K): boolean {
    return this.#entries.delete(key);
  }

  async getOrLoad(key: K, load: (key: K) => Promise<V | undefined>): Promise<V | undefined> {
    const cached = this.get(key);
    if (cached !== undefined) return cached;
    const loaded = await load(key);
    if (loaded !== undefined) this.set(key, loaded);
    return loaded;
  }
}

export class CachedRepository<T extends HasId> implements Repository<T> {
  readonly cache: TtlCache<string, T>;

  constructor(private readonly inner: Repository<T>, options: CacheOptions) {
    this.cache = new TtlCache(options);
  }

  find(id: string): Promise<T | undefined> {
    return this.cache.getOrLoad(id, key => this.inner.find(key));
  }

  async query(query?: Query<T>): Promise<Page<T>> {
    const page = await this.inner.query(query);
    page.items.forEach(item => this.cache.set(item.id, item));
    return page;
  }

  async save(item: T): Promise<T> {
    const saved = await this.inner.save(item);
    this.cache.set(saved.id, saved);
    return saved;
  }

  async remove(id: string): Promise<boolean> {
    this.cache.delete(id);
    return this.inner.remove(id);
  }
}
