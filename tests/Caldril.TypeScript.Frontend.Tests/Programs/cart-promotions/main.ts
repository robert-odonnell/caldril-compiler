import { Catalogue, allocate, formatCents, sum } from "./catalogue.ts";
import { PricingEngine, renderReceipt, savings } from "./engine.ts";
import type { Pricing } from "./engine.ts";
import { CartError, CouponError, CouponNotApplicableError, ExpiredCouponError } from "./errors.ts";
import type { Coupon, Promotion } from "./promotions.ts";

const catalogue = new Catalogue([
  { sku: "JKT", name: "Trail Jacket", category: "apparel", price: 8900 },
  { sku: "TEE", name: "Cotton Tee", category: "apparel", price: 1500 },
  { sku: "SOCK", name: "Wool Socks", category: "apparel", price: 650, clearance: true },
  { sku: "HDP", name: "Headphones", category: "electronics", price: 5999 },
  { sku: "CBL", name: "USB Cable", category: "electronics", price: 999 },
  { sku: "NOV", name: "Paperback Novel", category: "books", price: 1249 },
  { sku: "COF", name: "Coffee Beans", category: "grocery", price: 1125 },
]);

const promotions: Promotion[] = [
  { kind: "category-percent", id: "APP20", exclusive: true, category: "apparel", percentBp: 2000, skipClearance: true },
  { kind: "buy-n-get-m", id: "TEE3", exclusive: true, sku: "TEE", buy: 2, free: 1 },
  { kind: "bundle", id: "COMBO", exclusive: true, skus: ["HDP", "CBL", "NOV"], price: 6999 },
  { kind: "category-percent", id: "BOOK10", exclusive: false, category: "books", percentBp: 1000 },
  { kind: "spend-tiers", id: "SPEND", exclusive: false, tiers: [[10000, 500], [20000, 1500], [40000, 4000]] },
  { kind: "coupon", id: "WELCOME", exclusive: false, code: "WELCOME10", expiresOn: 200, percentBp: 1000, minSpend: 5000 },
  {
    kind: "coupon",
    id: "TECH25",
    exclusive: true,
    code: "TECH25",
    expiresOn: 150,
    amountOff: 2500,
    minSpend: 7500,
    category: "electronics",
  },
  { kind: "coupon", id: "SUMMER", exclusive: false, code: "SUMMER5", expiresOn: 90, amountOff: 500 },
  { kind: "free-shipping", id: "SHIP", exclusive: false, minSpend: 7500 },
];

function couponProblem(error: { readonly name: string; readonly message: string }): string {
  if (error instanceof ExpiredCouponError) {
    return `${error.name}: ${error.message} (day ${error.expiredOn}; today is day ${error.today})`;
  }
  if (error instanceof CouponNotApplicableError && error.shortBy > 0) {
    return `${error.name}: ${error.message} (short by ${formatCents(error.shortBy)})`;
  }
  return `${error.name}: ${error.message}`;
}

// Every discount must be accounted for line by line, and the total must add up.
function reconciles(pricing: Pricing): boolean {
  const byLine = sum(pricing.lines.map((line) => sum(line.discounts.map((entry) => entry[1]))));
  const byPromotion = sum(pricing.applied.map((entry) => entry[1])) - pricing.shippingDiscount;
  const net = sum(pricing.lines.map((line) => line.net));
  const linesAgree = pricing.lines.every((line) => line.gross - sum(line.discounts.map((entry) => entry[1])) === line.net);
  const total = net + pricing.tax + pricing.shipping - pricing.shippingDiscount;
  return byLine === pricing.discount && byPromotion === pricing.discount && linesAgree && total === pricing.total;
}

function checkout(
  title: string,
  engine: PricingEngine,
  items: ReadonlyArray<[string, number]>,
  codes: ReadonlyArray<string>,
  receipt: boolean,
): void {
  try {
    const lines = catalogue.cart(items);
    const coupons: Coupon[] = [];
    for (const code of codes) {
      try {
        coupons.push(engine.redeem(code, lines));
      } catch (error) {
        if (!(error instanceof CouponError)) {
          throw error;
        }
        console.log(`${title}: ${couponProblem(error)}`);
      }
    }
    const [pricing, search] = engine.price(lines, coupons);
    const ranking = search.ranking.slice(0, 3).map(([ids, saved]) => `${ids} ${formatCents(saved)}`);
    console.log(`${title}: ${search.ranking.length} of ${search.tried} exclusive sets usable, best: ${ranking.join(", ")}`);
    if (receipt) {
      for (const line of renderReceipt(pricing)) {
        console.log(line);
      }
    }
    const used = pricing.applied.map(([id, amount]) => `${id} ${formatCents(amount)}`).join(", ");
    console.log(`  promotions: ${used === "" ? "none" : used}`);
    console.log(`  total ${formatCents(pricing.total)}, saved ${formatCents(savings(pricing))}, reconciles: ${reconciles(pricing)}`);
  } catch (error) {
    if (!(error instanceof CartError)) {
      throw error;
    }
    console.log(`${title}: ${error.name} for ${error.sku}: ${error.message}`);
  }
}

const splits: ReadonlyArray<[number, number[]]> = [
  [1000, [1, 1, 1]],
  [100, [3, 3, 1]],
  [5, [0, 0]],
];
const shares = splits.map(([total, weights]) => `${total} by ${weights.join(":")} = ${allocate(total, weights).join("+")}`);
console.log(`largest remainder: ${shares.join("; ")}`);

const day120 = new PricingEngine(promotions, 120);
const big: ReadonlyArray<[string, number]> = [["JKT", 2], ["TEE", 3], ["SOCK", 4], ["HDP", 1], ["CBL", 1], ["NOV", 1], ["COF", 2]];
checkout("big cart, day 120", day120, big, ["WELCOME10", "TECH25"], true);
checkout("spend threshold", day120, [["TEE", 4], ["COF", 4], ["CBL", 1]], [], true);
checkout("seven tees in two entries", day120, [["TEE", 4], ["TEE", 3], ["NOV", 1]], [], false);
checkout("small cart", day120, [["NOV", 1], ["COF", 2]], [], false);
checkout("bad codes", day120, [["JKT", 1], ["COF", 1]], ["NOPE", "SUMMER5", "TECH25", "welcome10"], false);
checkout("short of the minimum", day120, [["TEE", 2], ["SOCK", 1]], ["WELCOME10"], false);
checkout("big cart, day 160", new PricingEngine(promotions, 160), big, ["WELCOME10", "TECH25"], false);
checkout("unknown product", day120, [["TEE", 1], ["XYZ", 2]], [], false);
checkout("bad quantity", day120, [["TEE", 1.5]], [], false);
checkout("no quantity", day120, [["COF", 0]], [], false);
