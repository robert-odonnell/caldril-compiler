import type { Entity, Repository } from "./repository.ts";

export interface CacheOptions {
  readonly capacity: number;
  readonly ttl: number;
  readonly now: () => number;
}

interface Entry<V> {
  readonly value: V;
  readonly expires: number;
}

/** The least recently used entry goes first. */
export class LruCache<K, V> {
  private readonly entries = new Map<K, Entry<V>>();
  readonly stats = { hits: 0, misses: 0, evictions: 0 };

  constructor(private readonly options: CacheOptions) {}

  get(key: K): V | undefined {
    const entry = this.entries.get(key);
    if (!entry || entry.expires <= this.options.now()) {
      this.stats.misses++;
      this.entries.delete(key);
      return undefined;
    }
    this.stats.hits++;
    this.entries.delete(key);
    this.entries.set(key, entry);
    return entry.value;
  }

  set(key: K, value: V): void {
    this.entries.delete(key);
    this.entries.set(key, { value, expires: this.options.now() + this.options.ttl });
    if (this.entries.size > this.options.capacity) {
      const [oldest] = this.entries.keys();
      this.entries.delete(oldest!);
      this.stats.evictions++;
    }
  }

  delete = (key: K): boolean => this.entries.delete(key);

  clear(): void {
    this.entries.clear();
  }

  keys(): K[] {
    return [...this.entries.keys()];
  }
}

const absent = Symbol("absent");

export class CachedRepository<T extends Entity<Id>, Id = T["id"]> implements Repository<T, Id> {
  readonly byId: LruCache<Id, T | typeof absent>;
  private readonly queries: LruCache<string, readonly T[]>;
  private readonly loading = new Map<Id, Promise<T | undefined>>();

  constructor(private readonly inner: Repository<T, Id>, options: CacheOptions) {
    this.byId = new LruCache(options);
    this.queries = new LruCache({ ...options, capacity: 2 });
  }

  async get(id: Id): Promise<T | undefined> {
    const known = this.byId.get(id);
    if (known !== undefined) return known === absent ? undefined : known;
    let pending = this.loading.get(id);
    if (!pending) {
      pending = this.inner.get(id).finally(() => this.loading.delete(id));
      this.loading.set(id, pending);
    }
    const item = await pending;
    this.byId.set(id, item ?? absent);
    return item;
  }

  async find(where: Partial<T>): Promise<T[]> {
    const key = JSON.stringify(where);
    const known = this.queries.get(key);
    if (known) return [...known];
    const items = await this.inner.find(where);
    this.queries.set(key, items);
    for (const item of items) this.byId.set(item.id, item);
    return items;
  }

  async save(item: T): Promise<void> {
    await this.inner.save(item);
    this.byId.set(item.id, item);
    this.queries.clear();
  }

  async remove(id: Id): Promise<boolean> {
    const [removed] = await Promise.all([this.inner.remove(id), Promise.resolve(this.byId.delete(id))]);
    if (removed) this.queries.clear();
    return removed;
  }
}
