import { MemoryRepository, type HasId } from "./repository.ts";

export interface Timestamps {
  readonly createdAt: number;
  updatedAt?: number;
}

export interface Product extends HasId, Timestamps {
  readonly name: string;
  readonly price: number;
  readonly category: "tool" | "toy" | "book";
  readonly stock: number;
}

export class ProductRepository extends MemoryRepository<Product> {
  constructor(private readonly now: () => number, products: Iterable<Product>) {
    super("products", (item, change) => ({
      id: item.id,
      name: change.name ?? item.name,
      price: change.price ?? item.price,
      category: change.category ?? item.category,
      stock: change.stock ?? item.stock,
      createdAt: change.createdAt ?? item.createdAt,
      updatedAt: "updatedAt" in change ? change.updatedAt : item.updatedAt,
    }), products);
  }

  override async save(item: Product) {
    const { id, name, price, category, stock, createdAt } = item;
    return super.save({ id, name, price, category, stock, createdAt, updatedAt: this.now() });
  }

  async inCategory(category: Product["category"]): Promise<string[]> {
    const names: string[] = [];
    for await (const { name } of this.all({ where: p => p.category === category, orderBy: { by: p => p.name }, limit: 2 })) names.push(name);
    return names;
  }

  async stockByCategory(): Promise<Partial<Record<Product["category"], number>>> {
    const totals: Partial<Record<Product["category"], number>> = {};
    for await (const { category, stock } of this.all({ limit: 3 })) totals[category] = (totals[category] ?? 0) + stock;
    return totals;
  }
}
