import { formatCents } from "./money.ts";

export abstract class Plan {
  readonly code: string;
  readonly name: string;

  constructor(code: string, name: string) {
    this.code = code;
    this.name = name;
  }

  /** The price of one cycle for this many seats, in cents. */
  abstract price(seats: number): number;

  /** The most seats the plan covers, or undefined when it has no limit. */
  get seatLimit(): number | undefined {
    return undefined;
  }

  describe(seats: number): string {
    return `${this.name}, ${seats} seats`;
  }
}

export class FlatPlan extends Plan {
  private readonly amount: number;
  private readonly includedSeats: number;

  constructor(code: string, name: string, amount: number, includedSeats: number) {
    super(code, name);
    this.amount = amount;
    this.includedSeats = includedSeats;
  }

  override price(_seats: number): number {
    return this.amount;
  }

  override get seatLimit(): number | undefined {
    return this.includedSeats;
  }

  override describe(_seats: number): string {
    return `${this.name}, flat for up to ${this.includedSeats} seats`;
  }
}

export class PerSeatPlan extends Plan {
  private readonly perSeat: number;
  private readonly minimumSeats: number;

  constructor(code: string, name: string, perSeat: number, minimumSeats: number) {
    super(code, name);
    this.perSeat = perSeat;
    this.minimumSeats = minimumSeats;
  }

  override price(seats: number): number {
    return Math.max(seats, this.minimumSeats) * this.perSeat;
  }

  override describe(seats: number): string {
    return `${super.describe(seats)} at ${formatCents(this.perSeat)}`;
  }
}

/** Seats up to `upTo` (counted from the first seat) cost `unitPrice` each. */
export interface Tier {
  readonly upTo: number;
  readonly unitPrice: number;
}

/** Graduated pricing: each seat is charged at the rate of the tier it falls in. */
export class TieredPlan extends Plan {
  private readonly tiers: ReadonlyArray<Tier>;

  constructor(code: string, name: string, tiers: ReadonlyArray<Tier>) {
    super(code, name);
    this.tiers = tiers;
  }

  /** How many of the seats fall in each tier, with that tier's rate. */
  private split(seats: number): Array<[number, number]> {
    const parts: Array<[number, number]> = [];
    let counted = 0;
    for (const tier of this.tiers) {
      const inTier = Math.min(seats, tier.upTo) - counted;
      if (inTier > 0) {
        parts.push([inTier, tier.unitPrice]);
        counted += inTier;
      }
    }
    return parts;
  }

  override price(seats: number): number {
    return this.split(seats).reduce((sum, [count, unitPrice]) => sum + count * unitPrice, 0);
  }

  override describe(seats: number): string {
    const parts = this.split(seats).map(([count, unitPrice]) => `${count} at ${formatCents(unitPrice)}`);
    return `${super.describe(seats)} (${parts.join(" + ")})`;
  }
}

export interface AddOn {
  readonly code: string;
  readonly name: string;
  readonly unitPrice: number;
}

export type Discount =
  | { readonly kind: "percent"; readonly percent: number }
  | { readonly kind: "fixed"; readonly amount: number };

/** A coupon takes its discount off the next `cycles` renewal invoices after it is redeemed. */
export interface Coupon {
  readonly code: string;
  readonly discount: Discount;
  readonly cycles: number;
  readonly expiresOn: number;
}

export class Catalog {
  private readonly plans = new Map<string, Plan>();
  private readonly addOns = new Map<string, AddOn>();
  private readonly coupons = new Map<string, Coupon>();

  constructor(plans: ReadonlyArray<Plan>, addOns: ReadonlyArray<AddOn>, coupons: ReadonlyArray<Coupon>) {
    plans.forEach((plan) => this.plans.set(plan.code, plan));
    addOns.forEach((addOn) => this.addOns.set(addOn.code, addOn));
    coupons.forEach((coupon) => this.coupons.set(coupon.code, coupon));
  }

  plan(code: string): Plan {
    return found(this.plans.get(code), `plan ${code}`);
  }

  addOn(code: string): AddOn {
    return found(this.addOns.get(code), `add-on ${code}`);
  }

  coupon(code: string): Coupon {
    return found(this.coupons.get(code), `coupon ${code}`);
  }
}

function found<T>(item: T | undefined, what: string): T {
  if (item === undefined) {
    throw new Error(`the catalog has no ${what}`);
  }
  return item;
}
