import { Index, type HasId } from "Storage/index.ts";
export type { HasId } from "Storage/index.ts";

export interface Page<T> {
  readonly items: readonly T[];
  readonly next?: string;
}

export type Direction = "asc" | "desc";

export interface Query<T> {
  readonly where?: (item: T) => boolean;
  readonly orderBy?: { readonly by: (item: T) => string | number; readonly direction?: Direction };
  readonly limit?: number;
  readonly after?: string;
}

export interface Repository<T extends HasId> {
  find(id: string): Promise<T | undefined>;
  query(query?: Query<T>): Promise<Page<T>>;
  save(item: T): Promise<T>;
  remove(id: string): Promise<boolean>;
}

export class NotFoundError extends Error {
  constructor(readonly collection: string, readonly id: string) {
    super(`${collection}/${id} does not exist`);
    this.name = "NotFoundError";
  }
}

export abstract class BaseRepository<T extends HasId> implements Repository<T> {
  protected constructor(
    protected readonly collection: string,
    private readonly merge: (current: T, change: Partial<Omit<T, "id">>) => T,
  ) {}

  abstract find(id: string): Promise<T | undefined>;
  abstract query(query?: Query<T>): Promise<Page<T>>;
  abstract save(item: T): Promise<T>;
  abstract remove(id: string): Promise<boolean>;

  async get(id: string): Promise<T> {
    const found = await this.find(id);
    if (!found) throw new NotFoundError(this.collection, id);
    return found;
  }

  async update(id: string, change: Partial<Omit<T, "id">> | ((current: T) => T)): Promise<T> {
    const current = await this.get(id);
    return this.save(typeof change === "function" ? change(current) : this.merge(current, change));
  }

  async *all(query: Omit<Query<T>, "after"> = {}): AsyncGenerator<T, void, undefined> {
    let after: string | undefined;
    do {
      const page: Page<T> = await this.query({ where: query.where, orderBy: query.orderBy, limit: query.limit, after });
      yield* page.items;
      after = page.next;
    } while (after !== undefined);
  }
}

export class MemoryRepository<T extends HasId> extends BaseRepository<T> {
  private readonly items = new Index<T>();
  reads = 0;

  constructor(collection: string, merge: (current: T, change: Partial<Omit<T, "id">>) => T, initial: Iterable<T> = []) {
    super(collection, merge);
    for (const item of initial) this.items.save(item);
  }

  async find(id: string) {
    this.reads++;
    return this.items.find(id);
  }

  async query({ where, orderBy, limit = 10, after }: Query<T> = {}): Promise<Page<T>> {
    this.reads++;
    let found: T[] = [];
    this.items.each(item => { found.push(item); });
    if (where) found = found.filter(where);
    if (orderBy) {
      const { by, direction = "asc" } = orderBy;
      const sign = direction === "asc" ? 1 : -1;
      found.sort((a, b) => {
        const [x, y] = [by(a), by(b)];
        if (typeof x === "string" || typeof y === "string") return String(x) < String(y) ? -sign : String(x) > String(y) ? sign : 0;
        return (x - y) * sign;
      });
    }
    const start = after !== undefined ? found.findIndex(item => item.id === after) + 1 : 0;
    const items = found.slice(start, start + limit);
    const last = items.at(-1);
    return start + limit < found.length && last ? { items, next: last.id } : { items };
  }

  async save(item: T) {
    this.items.save(item);
    return item;
  }

  async remove(id: string) {
    return this.items.remove(id);
  }
}
