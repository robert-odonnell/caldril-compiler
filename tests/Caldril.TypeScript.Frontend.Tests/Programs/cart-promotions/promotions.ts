import { divRound, percentOf, sum } from "./catalogue.ts";
import type { CartLine, Category } from "./catalogue.ts";

interface PromotionBase {
  readonly id: string;
  // An exclusive promotion does not share a cart line with another exclusive promotion.
  readonly exclusive: boolean;
}

export interface CategoryPercent extends PromotionBase {
  readonly kind: "category-percent";
  readonly category: Category;
  readonly percentBp: number;
  readonly skipClearance?: boolean;
}

export interface BuyNGetM extends PromotionBase {
  readonly kind: "buy-n-get-m";
  readonly sku: string;
  readonly buy: number;
  readonly free: number;
}

export interface Bundle extends PromotionBase {
  readonly kind: "bundle";
  readonly skus: ReadonlyArray<string>;
  readonly price: number;
}

export interface SpendTiers extends PromotionBase {
  readonly kind: "spend-tiers";
  readonly tiers: ReadonlyArray<[number, number]>;
}

export interface Coupon extends PromotionBase {
  readonly kind: "coupon";
  readonly code: string;
  readonly expiresOn: number;
  readonly percentBp?: number;
  readonly amountOff?: number;
  readonly minSpend?: number;
  readonly category?: Category;
}

export interface FreeShipping extends PromotionBase {
  readonly kind: "free-shipping";
  readonly minSpend: number;
}

export type Promotion = CategoryPercent | BuyNGetM | Bundle | SpendTiers | Coupon | FreeShipping;

// Promotions run in stages: unit offers first, then category discounts, coupons, spend
// thresholds, and shipping last. Within a stage they keep their listed order.
export function stageOf(promotion: Promotion): number {
  switch (promotion.kind) {
    case "buy-n-get-m":
    case "bundle":
      return 1;
    case "category-percent":
      return 2;
    case "coupon":
      return 3;
    case "spend-tiers":
      return 4;
    case "free-shipping":
      return 5;
    default: {
      const unreachable: never = promotion;
      return unreachable;
    }
  }
}

// What a promotion is worth on the cart as it stands: an amount, and per line the value it
// was earned on, by which the amount is later shared out. Shipping offers have no line weights.
export interface Offer {
  readonly amount: number;
  readonly weights: ReadonlyArray<number>;
  readonly onShipping: boolean;
}

function lineOffer(amount: number, weights: ReadonlyArray<number>): Offer | undefined {
  return amount > 0 ? { amount, weights, onShipping: false } : undefined;
}

// `net` holds each line's amount after the discounts applied so far.
export function evaluate(
  promotion: Promotion,
  lines: ReadonlyArray<CartLine>,
  net: ReadonlyArray<number>,
  shipping: number,
): Offer | undefined {
  const subtotal = sum(net);
  switch (promotion.kind) {
    case "category-percent": {
      const weights = lines.map((line, i) => {
        const skipped = promotion.skipClearance === true && line.product.clearance === true;
        return line.product.category === promotion.category && !skipped ? net[i] : 0;
      });
      return lineOffer(percentOf(sum(weights), promotion.percentBp), weights);
    }
    case "buy-n-get-m": {
      const weights = lines.map((line, i) => {
        const freeUnits = Math.floor(line.quantity / (promotion.buy + promotion.free)) * promotion.free;
        return line.product.sku === promotion.sku ? divRound(freeUnits * net[i], line.quantity) : 0;
      });
      return lineOffer(sum(weights), weights);
    }
    case "bundle": {
      const counts = promotion.skus.map((sku) => lines.find((line) => line.product.sku === sku)?.quantity ?? 0);
      const bundles = counts.reduce((least, count) => Math.min(least, count), counts.length === 0 ? 0 : counts[0]);
      const weights = lines.map((line, i) =>
        promotion.skus.includes(line.product.sku) ? divRound(bundles * net[i], line.quantity) : 0,
      );
      return lineOffer(sum(weights) - bundles * promotion.price, weights);
    }
    case "spend-tiers": {
      let off = 0;
      for (const [threshold, amount] of promotion.tiers) {
        off = subtotal >= threshold ? Math.max(off, amount) : off;
      }
      return lineOffer(Math.min(off, subtotal), net);
    }
    case "coupon": {
      if (subtotal < (promotion.minSpend ?? 0)) {
        return undefined;
      }
      const weights = lines.map((line, i) =>
        promotion.category === undefined || line.product.category === promotion.category ? net[i] : 0,
      );
      const base = sum(weights);
      const amount =
        promotion.percentBp === undefined
          ? Math.min(promotion.amountOff ?? 0, base)
          : percentOf(base, promotion.percentBp);
      return lineOffer(amount, weights);
    }
    case "free-shipping":
      return subtotal >= promotion.minSpend && shipping > 0
        ? { amount: shipping, weights: lines.map(() => 0), onShipping: true }
        : undefined;
    default: {
      const unreachable: never = promotion;
      return unreachable;
    }
  }
}
