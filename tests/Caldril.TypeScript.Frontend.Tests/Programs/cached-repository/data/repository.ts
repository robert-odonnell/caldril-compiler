export interface Entity<Id> {
  readonly id: Id;
}

export type Predicate<T> = (item: T) => boolean;

export interface Repository<T extends Entity<Id>, Id = T["id"]> {
  get(id: Id): Promise<T | undefined>;
  find(where: Partial<T>): Promise<T[]>;
  save(item: T): Promise<void>;
  remove(id: Id): Promise<boolean>;
}

export class MemoryRepository<T extends Entity<Id>, Id = T["id"]> implements Repository<T, Id> {
  protected readonly items = new Map<Id, T>();

  constructor(private readonly matches: (item: T, where: Partial<T>) => boolean, items: Iterable<T> = []) {
    for (const item of items) this.items.set(item.id, item);
  }

  async get(id: Id): Promise<T | undefined> {
    return this.items.get(id);
  }

  async find(where: Partial<T>): Promise<T[]> {
    return [...this.items.values()].filter(item => this.matches(item, where));
  }

  async save(item: T): Promise<void> {
    this.items.set(item.id, item);
  }

  async remove(id: Id): Promise<boolean> {
    return this.items.delete(id);
  }
}
