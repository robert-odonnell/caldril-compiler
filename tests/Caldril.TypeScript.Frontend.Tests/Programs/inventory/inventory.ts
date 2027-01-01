import { StockError, type Category, type Product, type ProductUpdate } from "./model.ts";

export interface Movement {
  sku: string;
  change: number;
  reason: "received" | "sold" | "adjusted";
}

export class Inventory {
  private readonly products = new Map<string, Product>();
  private readonly movements: Movement[] = [];

  add(product: Product): void {
    if (this.products.has(product.sku)) {
      throw new StockError(product.sku, "already exists");
    }
    this.products.set(product.sku, { ...product });
  }

  find(sku: string): Product {
    const product = this.products.get(sku);
    if (!product) {
      throw new StockError(sku, "unknown product");
    }
    return product;
  }

  update(sku: string, changes: ProductUpdate): Product {
    const product = this.find(sku);
    const updated: Product = { ...product, ...changes };
    this.products.set(sku, updated);
    return updated;
  }

  receive(sku: string, quantity: number): void {
    const product = this.find(sku);
    if (product.discontinued === true) {
      throw new StockError(sku, "is discontinued");
    }
    product.quantity += quantity;
    this.movements.push({ sku, change: quantity, reason: "received" });
  }

  sell(sku: string, quantity: number): number {
    const product = this.find(sku);
    if (quantity > product.quantity) {
      throw new StockError(sku, `only ${product.quantity} in stock, ${quantity} requested`);
    }
    product.quantity -= quantity;
    this.movements.push({ sku, change: -quantity, reason: "sold" });
    return quantity * product.unitPrice;
  }

  adjust(sku: string, counted: number): number {
    const product = this.find(sku);
    const difference = counted - product.quantity;
    if (difference !== 0) {
      product.quantity = counted;
      this.movements.push({ sku, change: difference, reason: "adjusted" });
    }
    return difference;
  }

  list(filter?: (product: Product) => boolean): Product[] {
    const all = [...this.products.values()];
    return filter === undefined ? all : all.filter(filter);
  }

  byCategory(): Map<Category, Product[]> {
    const groups = new Map<Category, Product[]>();
    for (const product of this.products.values()) {
      const group = groups.get(product.category) ?? [];
      group.push(product);
      groups.set(product.category, group);
    }
    return groups;
  }

  history(sku?: string): Movement[] {
    return sku === undefined ? this.movements.slice() : this.movements.filter((m) => m.sku === sku);
  }
}
