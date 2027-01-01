import { CATEGORY_NAMES, Category, type Product } from "./model.ts";
import type { Inventory } from "./inventory.ts";

export function money(value: number): string {
  return value.toFixed(2);
}

export function stockValue(products: Product[]): number {
  return products.reduce((total, p) => total + p.unitPrice * p.quantity, 0);
}

export function lowStock(inventory: Inventory): Product[] {
  return inventory
    .list((p) => p.discontinued !== true && p.quantity <= p.reorderLevel)
    .sort((a, b) => a.quantity - b.quantity);
}

export function categoryReport(inventory: Inventory): string[] {
  const lines: string[] = [];
  const groups = inventory.byCategory();
  for (const category of [Category.Hardware, Category.Garden, Category.Kitchen, Category.Toys]) {
    const products = groups.get(category) ?? [];
    const units = products.reduce((sum, p) => sum + p.quantity, 0);
    lines.push(`${CATEGORY_NAMES[category].padEnd(9)} ${String(products.length).padStart(2)} products ${String(units).padStart(4)} units  $${money(stockValue(products)).padStart(9)}`);
  }
  return lines;
}
