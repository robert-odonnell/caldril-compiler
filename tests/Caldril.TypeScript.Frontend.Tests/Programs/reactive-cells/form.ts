import { Computed, Signal } from "./cells.ts";
import type { Runtime } from "./runtime.ts";

export function money(cents: number): string {
  return `${Math.floor(cents / 100)}.${String(cents % 100).padStart(2, "0")}`;
}

function sameList(a: readonly string[], b: readonly string[]): boolean {
  return a.length === b.length && a.every((item, index) => item === b[index]);
}

/** An order form: a few inputs, and everything shown on the form derived from them. */
export class OrderForm {
  readonly quantity: Signal<number>;
  readonly unitCents: Signal<number>;
  readonly coupon: Signal<string>;
  readonly country: Signal<string>;
  readonly express: Signal<boolean>;

  readonly subtotal: Computed<number>;
  readonly bulk: Computed<boolean>;
  readonly code: Computed<string>;
  readonly couponRate: Computed<number>;
  readonly discount: Computed<number>;
  readonly net: Computed<number>;
  readonly taxRate: Computed<number>;
  readonly tax: Computed<number>;
  readonly shipping: Computed<number>;
  readonly total: Computed<number>;
  readonly errors: Computed<readonly string[]>;
  readonly summary: Computed<string>;

  /** The derived nodes in the order they are reported in. */
  static readonly NODES: readonly string[] = [
    "subtotal", "bulk", "code", "couponRate", "discount", "net", "taxRate", "tax", "shipping", "total", "errors", "summary",
  ];

  constructor(runtime: Runtime, coupons: ReadonlyMap<string, number>, taxRates: ReadonlyMap<string, number>) {
    this.quantity = new Signal(runtime, "quantity", 2);
    this.unitCents = new Signal(runtime, "unitCents", 1250);
    this.coupon = new Signal(runtime, "coupon", "");
    this.country = new Signal(runtime, "country", "NL");
    this.express = new Signal(runtime, "express", false);

    this.subtotal = new Computed(runtime, "subtotal", () => this.quantity.get() * this.unitCents.get());
    this.bulk = new Computed(runtime, "bulk", () => this.quantity.get() >= 10);
    this.code = new Computed(runtime, "code", () => this.coupon.get().trim().toUpperCase());
    this.couponRate = new Computed(runtime, "couponRate", () => coupons.get(this.code.get()) ?? 0);
    this.discount = new Computed(runtime, "discount", () => {
      const percent = this.couponRate.get() + (this.bulk.get() ? 5 : 0);
      return Math.round((this.subtotal.get() * percent) / 100);
    });
    this.net = new Computed(runtime, "net", () => this.subtotal.get() - this.discount.get());
    this.taxRate = new Computed(runtime, "taxRate", () => taxRates.get(this.country.get()) ?? 0);
    this.tax = new Computed(runtime, "tax", () => Math.round((this.net.get() * this.taxRate.get()) / 100));
    // Express delivery has a flat price, so it does not look at the order's value at all.
    this.shipping = new Computed(runtime, "shipping", (): number => {
      if (this.express.get()) {
        return 1500;
      }
      return this.net.get() >= 5000 ? 0 : 495;
    });
    this.total = new Computed(runtime, "total", () => this.net.get() + this.tax.get() + this.shipping.get());
    this.errors = new Computed<readonly string[]>(
      runtime,
      "errors",
      () => {
        const errors: string[] = [];
        if (this.quantity.get() < 1) {
          errors.push("quantity must be at least 1");
        }
        if (this.code.get() !== "" && this.couponRate.get() === 0) {
          errors.push(`unknown coupon ${this.code.get()}`);
        }
        return errors;
      },
      sameList,
    );
    // An invalid form shows its errors and never asks for the total.
    this.summary = new Computed(runtime, "summary", () => {
      const errors = this.errors.get();
      if (errors.length > 0) {
        return `invalid: ${errors.join("; ")}`;
      }
      return `net ${money(this.net.get())} + tax ${money(this.tax.get())} + shipping ${money(this.shipping.get())} = ${money(this.total.get())}`;
    });
  }
}
