import { CartError } from "./errors.ts";

export type Category = "apparel" | "electronics" | "books" | "grocery";

export interface Product {
  readonly sku: string;
  readonly name: string;
  readonly category: Category;
  readonly price: number;
  readonly clearance?: boolean;
}

export interface CartLine {
  readonly product: Product;
  readonly quantity: number;
}

// Sales tax per category, in basis points.
export const TAX_BP: Record<Category, number> = { apparel: 800, electronics: 2000, books: 500, grocery: 0 };
export const SHIPPING_FEE = 599;

export function formatCents(cents: number): string {
  const magnitude = Math.abs(cents);
  const text = `${Math.floor(magnitude / 100)}.${String(magnitude % 100).padStart(2, "0")}`;
  return cents < 0 ? `-${text}` : text;
}

export function divRound(numerator: number, denominator: number): number {
  return Math.floor((2 * numerator + denominator) / (2 * denominator));
}

export function percentOf(cents: number, basisPoints: number): number {
  return divRound(cents * basisPoints, 10000);
}

export function sum(values: ReadonlyArray<number>): number {
  return values.reduce((total, value) => total + value, 0);
}

// Splits a total over weights by the largest-remainder method: every share is the floor of
// its exact quota, and the cents left over go to the largest remainders, earlier lines first.
export function allocate(total: number, weights: ReadonlyArray<number>): number[] {
  const weightSum = sum(weights);
  if (weightSum === 0) {
    return weights.map(() => 0);
  }
  const shares = weights.map((weight) => Math.floor((total * weight) / weightSum));
  const remainder = (index: number): number => (total * weights[index]) % weightSum;
  const order = weights.map((_, index) => index).sort((a, b) => remainder(b) - remainder(a));
  let left = total - sum(shares);
  for (const index of order) {
    if (left === 0) {
      break;
    }
    shares[index] += 1;
    left -= 1;
  }
  return shares;
}

export class Catalogue {
  private readonly products = new Map<string, Product>();

  constructor(products: ReadonlyArray<Product>) {
    for (const product of products) {
      this.products.set(product.sku, product);
    }
  }

  find(sku: string): Product {
    const product = this.products.get(sku);
    if (product === undefined) {
      throw new CartError(sku, `no product has the SKU ${sku}`);
    }
    return product;
  }

  // Builds cart lines from SKU and quantity pairs; a repeated SKU adds to its line.
  cart(items: ReadonlyArray<[string, number]>): CartLine[] {
    const quantities = new Map<string, number>();
    for (const [sku, quantity] of items) {
      if (!Number.isInteger(quantity) || quantity <= 0) {
        throw new CartError(sku, `the quantity of ${sku} must be a positive whole number`);
      }
      quantities.set(sku, (quantities.get(sku) ?? 0) + quantity);
    }
    const lines: CartLine[] = [];
    for (const [sku, quantity] of quantities) {
      lines.push({ product: this.find(sku), quantity });
    }
    return lines;
  }
}
