import { SHIPPING_FEE, TAX_BP, allocate, formatCents, percentOf, sum } from "./catalogue.ts";
import type { CartLine } from "./catalogue.ts";
import { CouponNotApplicableError, ExpiredCouponError, UnknownCouponError } from "./errors.ts";
import { evaluate, stageOf } from "./promotions.ts";
import type { Coupon, Promotion } from "./promotions.ts";

export interface PricedLine {
  readonly line: CartLine;
  readonly gross: number;
  readonly discounts: ReadonlyArray<[string, number]>;
  readonly net: number;
  readonly tax: number;
}

export interface Pricing {
  readonly lines: ReadonlyArray<PricedLine>;
  readonly applied: ReadonlyArray<[string, number]>;
  readonly merchandise: number;
  readonly discount: number;
  readonly shipping: number;
  readonly shippingDiscount: number;
  readonly tax: number;
  readonly total: number;
}

// How the search over exclusive promotions went: every combination that could be applied,
// best first, as the ids chosen and the total saved.
export interface Search {
  readonly tried: number;
  readonly ranking: ReadonlyArray<[string, number]>;
}

export function savings(pricing: Pricing): number {
  return pricing.discount + pricing.shippingDiscount;
}

export class PricingEngine {
  private readonly promotions: Promotion[];
  private readonly today: number;

  constructor(promotions: ReadonlyArray<Promotion>, today: number) {
    this.promotions = [...promotions].sort((a, b) => stageOf(a) - stageOf(b));
    this.today = today;
  }

  // Checks a coupon code against the cart before any discount: it must exist, be in date,
  // meet its minimum spend and find a line of its category.
  redeem(code: string, lines: ReadonlyArray<CartLine>): Coupon {
    for (const promotion of this.promotions) {
      if (promotion.kind === "coupon" && promotion.code === code) {
        if (this.today > promotion.expiresOn) {
          throw new ExpiredCouponError(code, promotion.expiresOn, this.today);
        }
        const spend = sum(lines.map((line) => line.product.price * line.quantity));
        const minSpend = promotion.minSpend ?? 0;
        if (spend < minSpend) {
          const need = `needs a spend of ${formatCents(minSpend)}`;
          throw new CouponNotApplicableError(code, need, minSpend - spend);
        }
        const category = promotion.category;
        if (category !== undefined && !lines.some((line) => line.product.category === category)) {
          throw new CouponNotApplicableError(code, `needs an item from ${category}`, 0);
        }
        return promotion;
      }
    }
    throw new UnknownCouponError(code);
  }

  // Prices the cart with the automatic promotions and the redeemed coupons. Stackable
  // promotions always run; every subset of the exclusive ones is tried and the one that
  // saves the most wins (the earliest such subset when several tie).
  price(lines: ReadonlyArray<CartLine>, coupons: ReadonlyArray<Coupon>): [Pricing, Search] {
    const active = this.promotions.filter((p) => p.kind !== "coupon" || coupons.includes(p));
    const exclusives = active.filter((p) => p.exclusive);
    const subsets = 1 << exclusives.length;
    let best = this.run(lines, active, []);
    const ranking: Array<[string, number]> = [["none", savings(best)]];
    for (let mask = 1; mask < subsets; mask++) {
      const chosen = exclusives.filter((_, bit) => (mask & (1 << bit)) !== 0).map((p) => p.id);
      const pricing = this.attempt(lines, active, chosen);
      if (pricing !== undefined) {
        ranking.push([chosen.join("+"), savings(pricing)]);
        best = savings(pricing) > savings(best) ? pricing : best;
      }
    }
    ranking.sort((a, b) => b[1] - a[1]);
    return [best, { tried: subsets, ranking }];
  }

  // A chosen set is refused when one of its promotions earns nothing or two of them meet on a line.
  private attempt(lines: ReadonlyArray<CartLine>, active: ReadonlyArray<Promotion>, chosen: string[]): Pricing | undefined {
    const pricing = this.run(lines, active, chosen);
    const earned = chosen.every((id) => pricing.applied.some((entry) => entry[0] === id));
    const clash = pricing.lines.some((line) => line.discounts.filter((d) => chosen.includes(d[0])).length > 1);
    return earned && !clash ? pricing : undefined;
  }

  private run(lines: ReadonlyArray<CartLine>, active: ReadonlyArray<Promotion>, chosen: ReadonlyArray<string>): Pricing {
    const gross = lines.map((line) => line.product.price * line.quantity);
    const net = [...gross];
    const discounts: Array<Array<[string, number]>> = [];
    for (let i = 0; i < lines.length; i++) {
      discounts.push([]);
    }
    const applied: Array<[string, number]> = [];
    const shipping = lines.length === 0 ? 0 : SHIPPING_FEE;
    let shippingDiscount = 0;
    for (const promotion of active) {
      if (promotion.exclusive && !chosen.includes(promotion.id)) {
        continue;
      }
      const offer = evaluate(promotion, lines, net, shipping - shippingDiscount);
      if (offer === undefined) {
        continue;
      }
      applied.push([promotion.id, offer.amount]);
      if (offer.onShipping) {
        shippingDiscount += offer.amount;
        continue;
      }
      allocate(offer.amount, offer.weights).forEach((share, i) => {
        if (share > 0) {
          net[i] -= share;
          discounts[i].push([promotion.id, share]);
        }
      });
    }
    const priced = lines.map((line, i) => {
      const tax = percentOf(net[i], TAX_BP[line.product.category]);
      return { line, gross: gross[i], discounts: discounts[i], net: net[i], tax };
    });
    const tax = sum(priced.map((line) => line.tax));
    const merchandise = sum(gross);
    const discount = merchandise - sum(net);
    const total = sum(net) + tax + shipping - shippingDiscount;
    return { lines: priced, applied, merchandise, discount, shipping, shippingDiscount, tax, total };
  }
}

export function renderReceipt(pricing: Pricing): string[] {
  const out: string[] = [];
  for (const priced of pricing.lines) {
    const product = priced.line.product;
    const item = `${priced.line.quantity} x ${product.name}`.padEnd(20) + `@ ${formatCents(product.price)}`;
    const cuts = priced.discounts.map(([id, share]) => `${id} -${formatCents(share)}`).join(", ");
    const amounts = `${formatCents(priced.gross).padStart(7)}  net ${formatCents(priced.net).padStart(6)}`;
    out.push(`  ${item.padEnd(28)}${amounts}  tax ${formatCents(priced.tax).padStart(5)}  ${cuts}`.trimEnd());
  }
  const shipping = `shipping ${formatCents(pricing.shipping - pricing.shippingDiscount)}`;
  out.push(
    `  merchandise ${formatCents(pricing.merchandise)}, discounts -${formatCents(pricing.discount)}, ` +
      `${shipping}, tax ${formatCents(pricing.tax)}, TOTAL ${formatCents(pricing.total)}`,
  );
  return out;
}
