import { Account, Card } from "./account.ts";
import type { Status } from "./account.ts";
import { AccountClosedError, CouponExpiredError, SeatsInUseError } from "./errors.ts";
import { CYCLE_DAYS, formatCents, percentOf, prorate } from "./money.ts";
import type { Catalog } from "./plans.ts";

export interface InvoiceLine {
  readonly text: string;
  readonly amount: number;
}

export class Invoice {
  readonly number: string;
  readonly account: Account;
  readonly day: number;
  /** The plan the account was on when the invoice was written. */
  readonly planCode: string;
  readonly lines: InvoiceLine[] = [];
  /** The days on which payment was tried. */
  readonly attempts: number[] = [];
  status: "open" | "paid" | "written-off" = "open";
  retryOn: number | undefined;

  constructor(number: string, account: Account, day: number) {
    this.number = number;
    this.account = account;
    this.day = day;
    this.planCode = account.plan.code;
  }

  get total(): number {
    return this.lines.reduce((sum, line) => sum + line.amount, 0);
  }

  add(text: string, amount: number): void {
    this.lines.push({ text, amount });
  }
}

/** Days to wait after the first, second and third declined charge; a fourth decline is final. */
const RETRY_DELAYS: ReadonlyArray<number> = [3, 5, 7];

export class Biller {
  readonly accounts: Account[] = [];
  readonly invoices: Invoice[] = [];
  private readonly catalog: Catalog;

  constructor(catalog: Catalog) {
    this.catalog = catalog;
  }

  signUp(day: number, id: string, planCode: string, seats: number, seatsInUse: number, trialDays: number, card?: Card): string {
    const account = new Account(id, this.catalog.plan(planCode), seats, seatsInUse, card ?? new Card());
    this.accounts.push(account);
    if (trialDays === 0) {
      return `subscribed, ${this.renew(account, day)}`;
    }
    account.trialEndsOn = day + trialDays;
    return `trial until day ${account.trialEndsOn}`;
  }

  /** Moves the account to a plan and seat count; the rest of the current cycle is prorated. */
  changePlan(id: string, day: number, planCode: string, seats: number): string {
    const account = this.openAccount(id, day);
    const plan = this.catalog.plan(planCode);
    const allowed = Math.min(seats, plan.seatLimit ?? seats);
    if (allowed < account.seatsInUse) {
      throw new SeatsInUseError(id, day, allowed, account.seatsInUse);
    }
    const unusedText = account.plan.describe(account.seats);
    const before = account.plan.price(account.seats);
    account.plan = plan;
    account.seats = seats;
    if (account.status === "trial") {
      return "changed during the trial, nothing to charge";
    }
    const left = account.periodEnd - day;
    const unused = prorate(before, left);
    const charge = prorate(plan.price(seats), left);
    if (charge < unused) {
      account.credit += unused - charge;
      return `downgrade, ${formatCents(unused - charge)} credited for the ${left} days left`;
    }
    const invoice = this.open(account, day);
    invoice.add(`unused ${left} of ${CYCLE_DAYS} days: ${unusedText}`, 0 - unused);
    invoice.add(`remaining ${left} of ${CYCLE_DAYS} days: ${plan.describe(seats)}`, charge);
    return `upgrade, ${this.collect(invoice, day)}`;
  }

  addAddOn(id: string, day: number, code: string, quantity: number): string {
    const account = this.openAccount(id, day);
    const addOn = this.catalog.addOn(code);
    account.addOns.set(code, (account.addOns.get(code) ?? 0) + quantity);
    if (account.status === "trial") {
      return "added during the trial, nothing to charge";
    }
    const left = account.periodEnd - day;
    const invoice = this.open(account, day);
    invoice.add(`${addOn.name} x${quantity}, ${left} of ${CYCLE_DAYS} days`, prorate(addOn.unitPrice * quantity, left));
    return `add-on, ${this.collect(invoice, day)}`;
  }

  redeem(id: string, day: number, code: string): string {
    const account = this.openAccount(id, day);
    const coupon = this.catalog.coupon(code);
    if (day > coupon.expiresOn) {
      throw new CouponExpiredError(id, day, code, coupon.expiresOn);
    }
    account.coupon = coupon;
    account.couponCyclesLeft = coupon.cycles;
    return `coupon ${code} set for the next ${coupon.cycles} renewals`;
  }

  /** A trial ends at once; a paid subscription runs to the end of the cycle already paid for. */
  cancel(id: string, day: number): string {
    const account = this.openAccount(id, day);
    if (account.status === "trial") {
      this.close(account, day, "cancelled");
      return "trial cancelled, never billed";
    }
    account.cancelRequested = true;
    return `cancellation takes effect on day ${account.periodEnd}`;
  }

  /** The day's scheduled work: trials that end, renewals, cancellations and payment retries. */
  runDay(day: number): void {
    for (const account of this.accounts) {
      if (account.status === "trial" && account.trialEndsOn === day) {
        this.renew(account, day);
      } else if (account.paying && account.periodEnd === day) {
        if (account.cancelRequested) {
          this.close(account, day, "cancelled");
        } else {
          this.renew(account, day);
        }
      }
    }
    for (const invoice of this.invoices) {
      if (invoice.status === "open" && invoice.retryOn === day) {
        this.collect(invoice, day);
      }
    }
  }

  /** What the account pays for a full cycle at list price: its plan and its add-ons. */
  recurring(account: Account): number {
    let amount = account.plan.price(account.seats);
    for (const [code, quantity] of account.addOns) {
      amount += this.catalog.addOn(code).unitPrice * quantity;
    }
    return amount;
  }

  private openAccount(id: string, day: number): Account {
    const account = this.accounts.find((candidate) => candidate.id === id);
    if (account === undefined) {
      throw new Error(`no account ${id}`);
    }
    if (account.closed) {
      throw new AccountClosedError(id, day, account.status, account.endedOn ?? day);
    }
    return account;
  }

  private open(account: Account, day: number): Invoice {
    const invoice = new Invoice(`INV-${(this.invoices.length + 1).toString().padStart(3, "0")}`, account, day);
    this.invoices.push(invoice);
    return invoice;
  }

  private close(account: Account, day: number, status: Status): void {
    account.status = status;
    account.endedOn = day;
  }

  /** Starts a cycle on `day` and bills it in advance. */
  private renew(account: Account, day: number): string {
    if (account.status === "trial") {
      account.status = "active";
    }
    account.periodEnd = day + CYCLE_DAYS;
    const invoice = this.open(account, day);
    invoice.add(account.plan.describe(account.seats), account.plan.price(account.seats));
    for (const [code, quantity] of account.addOns) {
      const addOn = this.catalog.addOn(code);
      invoice.add(`${addOn.name} x${quantity}`, addOn.unitPrice * quantity);
    }
    const coupon = account.coupon;
    if (coupon !== undefined && account.couponCyclesLeft > 0) {
      const subtotal = invoice.total;
      const discount = coupon.discount;
      const off = discount.kind === "percent" ? percentOf(subtotal, discount.percent) : Math.min(subtotal, discount.amount);
      account.couponCyclesLeft--;
      invoice.add(`coupon ${coupon.code}, ${coupon.cycles - account.couponCyclesLeft} of ${coupon.cycles}`, 0 - off);
    }
    if (account.credit > 0) {
      const used = Math.min(account.credit, invoice.total);
      account.credit -= used;
      invoice.add("credit from the downgrade", 0 - used);
    }
    return this.collect(invoice, day);
  }

  /** Tries to charge the card; a decline schedules a retry, and the last decline suspends. */
  private collect(invoice: Invoice, day: number): string {
    const account = invoice.account;
    invoice.attempts.push(day);
    invoice.retryOn = undefined;
    if (account.card.accepts(day)) {
      invoice.status = "paid";
      if (account.status === "past-due") {
        account.status = "active";
      }
      return `${invoice.number} for ${formatCents(invoice.total)} paid`;
    }
    const delay = RETRY_DELAYS.at(invoice.attempts.length - 1);
    if (delay === undefined) {
      invoice.status = "written-off";
      this.close(account, day, "suspended");
      return `${invoice.number} written off, account suspended`;
    }
    account.status = "past-due";
    invoice.retryOn = day + delay;
    return `${invoice.number} declined, retry on day ${day + delay}`;
  }
}
