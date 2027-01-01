export interface HasId { readonly id: string }

export class Index<T extends HasId> {
  private readonly entries = new Map<string, T>();

  save(item: T): T {
    this.entries.set(item.id, item);
    return item;
  }

  async find(id: string): Promise<T | undefined> {
    return this.entries.get(id);
  }

  each(visit: (item: T) => void): void { this.entries.forEach(visit); }
  remove(id: string): boolean { return this.entries.delete(id); }
}
