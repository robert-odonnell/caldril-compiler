import type { Coupon, Plan } from "./plans.ts";

export type Status = "trial" | "active" | "past-due" | "suspended" | "cancelled";

/** A payment card that declines every charge made from `declinesFrom` through `declinesThrough`. */
export class Card {
  private readonly declinesFrom: number;
  private readonly declinesThrough: number;

  constructor(declinesFrom: number = 0, declinesThrough: number = -1) {
    this.declinesFrom = declinesFrom;
    this.declinesThrough = declinesThrough;
  }

  accepts(day: number): boolean {
    return day < this.declinesFrom || day > this.declinesThrough;
  }
}

export class Account {
  readonly id: string;
  readonly card: Card;
  plan: Plan;
  seats: number;
  seatsInUse: number;
  status: Status = "trial";
  /** Add-on code to quantity. */
  readonly addOns = new Map<string, number>();
  trialEndsOn = 0;
  periodEnd = 0;
  cancelRequested = false;
  endedOn: number | undefined;
  /** Money owed to the customer by a downgrade, taken off the next invoices. */
  credit = 0;
  coupon: Coupon | undefined;
  couponCyclesLeft = 0;

  constructor(id: string, plan: Plan, seats: number, seatsInUse: number, card: Card) {
    this.id = id;
    this.plan = plan;
    this.seats = seats;
    this.seatsInUse = seatsInUse;
    this.card = card;
  }

  /** Subscribed and billed: past the trial and not ended. */
  get paying(): boolean {
    return this.status === "active" || this.status === "past-due";
  }

  get closed(): boolean {
    return this.status === "suspended" || this.status === "cancelled";
  }
}
