export interface MeterRead {
  day: number;
  register: number;
}

export interface Charge {
  label: string;
  cents: number;
}

export abstract class Contract {
  static issued = 0;
  readonly serial: number;
  readonly holder: string;
  private history: MeterRead[] = [];
  constructor(holder: string) {
    this.holder = holder;
    this.serial = ++Contract.issued;
  }
  abstract readonly product: string;
  protected abstract quote(units: number, days: number): Charge[];
  record(read: MeterRead): Charge[] {
    if (!Number.isSafeInteger(read.register) || read.register < 0)
      throw new Error("invalid register");
    const last = this.history.at(-1);
    if (last === undefined) {
      this.history.push({ ...read });
      return [];
    }
    if (read.day <= last.day || read.register < last.register)
      throw new Error("reading precedes last bill");
    const charges = this.quote(
      read.register - last.register,
      read.day - last.day,
    );
    this.history.push({ ...read });
    return charges;
  }
  get readings(): number {
    return this.history.length;
  }
}

export class Metered extends Contract {
  readonly product: string = "metered";
  private unitRate = 8;
  get rate(): number {
    return this.unitRate;
  }
  set rate(cents: number) {
    if (!Number.isSafeInteger(cents) || cents <= 0)
      throw new Error("invalid unit rate");
    this.unitRate = cents;
  }
  protected quote(units: number, days: number): Charge[] {
    return [
      { label: "standing", cents: days * 4 },
      { label: "units", cents: units * this.rate },
    ];
  }
}

export class Allowance extends Metered {
  override readonly product: string = "allowance";
  protected override quote(units: number, days: number): Charge[] {
    const base = super.quote(units, days);
    base.push({
      label: "daily allowance",
      cents: -Math.min(units, days * 2) * this.rate,
    });
    return base;
  }
}

export class Capped extends Allowance {
  override readonly product: string = "capped";
  protected override quote(units: number, days: number): Charge[] {
    const charges = super.quote(units, days);
    const subtotal = charges.reduce((n, c) => n + c.cents, 0);
    if (subtotal > days * 20)
      charges.push({ label: "cap", cents: days * 20 - subtotal });
    return charges;
  }
}
