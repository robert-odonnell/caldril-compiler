export enum Category {
  Hardware,
  Garden,
  Kitchen,
  Toys,
}

export const CATEGORY_NAMES: Record<Category, string> = {
  [Category.Hardware]: "Hardware",
  [Category.Garden]: "Garden",
  [Category.Kitchen]: "Kitchen",
  [Category.Toys]: "Toys",
};

export interface Product {
  readonly sku: string;
  name: string;
  category: Category;
  unitPrice: number;
  quantity: number;
  reorderLevel: number;
  discontinued?: boolean;
}

export type ProductUpdate = Partial<Pick<Product, "name" | "unitPrice" | "reorderLevel" | "discontinued">>;

export class StockError extends Error {
  constructor(
    readonly sku: string,
    message: string,
  ) {
    super(`${sku}: ${message}`);
    this.name = "StockError";
  }
}
