import { MemoryRepository, type Entity } from "./data/repository.ts";

export interface Product extends Entity<string> {
  readonly name: string;
  readonly category: "tools" | "garden";
  readonly price: number;
}

export class SlowProducts extends MemoryRepository<Product> {
  constructor(initial: Product[]) {
    super((item, where) =>
      (where.id === undefined || item.id === where.id) &&
      (where.name === undefined || item.name === where.name) &&
      (where.category === undefined || item.category === where.category) &&
      (where.price === undefined || item.price === where.price), initial);
  }

  readonly calls: string[] = [];

  override async get(id: string): Promise<Product | undefined> {
    this.calls.push(`get ${id}`);
    await new Promise(resolve => setTimeout(resolve, 1));
    return super.get(id);
  }

  override async find(where: Partial<Product>): Promise<Product[]> {
    const filter = Object.entries(where).map(([k, v]) => `${k}=${v}`).join("&");
    this.calls.push(`find ${filter !== "" ? filter : "all"}`);
    return super.find(where);
  }

  get size(): number {
    return this.items.size;
  }
}

export const products = (): Product[] => [
  { id: "h1", name: "hammer", category: "tools", price: 12 },
  { id: "s1", name: "saw", category: "tools", price: 18 },
  { id: "r1", name: "rake", category: "garden", price: 15 },
  { id: "g1", name: "gloves", category: "garden", price: 6 },
];
