const decimals = { EUR: 2, USD: 2, JPY: 0, KWD: 3 } as const;
export type Currency = keyof typeof decimals;
const symbols: Record<Currency, string> = { EUR: "€", USD: "$", JPY: "¥", KWD: "KD " };

export type Rounding = "half-up" | "half-even" | "down";

export class CurrencyMismatch extends TypeError {
  constructor(left: Currency, right: Currency) {
    super(`Cannot combine ${left} with ${right}`);
  }
}

const abs = (n: bigint): bigint => (n < 0n ? -n : n);

function divide(value: bigint, by: bigint, rounding: Rounding): bigint {
  const quotient = value / by;
  const twice = abs(value % by) * 2n;
  const up = rounding === "half-up" ? twice >= abs(by) : rounding === "half-even" ? twice > abs(by) || (twice === abs(by) && quotient % 2n !== 0n) : false;
  return up ? quotient + (value < 0n !== by < 0n ? -1n : 1n) : quotient;
}

/** An amount in the smallest unit of its currency. */
export class Money {
  static readonly #cache = new Map<Currency, Money>();

  private constructor(readonly units: bigint, readonly currency: Currency) {}

  static of(amount: number | string, currency: Currency): Money {
    const match = /^(-?)(\d+)(?:\.(\d+))?$/.exec(String(amount));
    if (!match) throw new RangeError(`Not an amount: ${amount}`);
    const [, sign, whole, fraction = ""] = match;
    const places = decimals[currency];
    if (fraction.length > places) throw new RangeError(`${currency} has ${places} decimals: ${amount}`);
    const units = BigInt(whole + fraction.padEnd(places, "0"));
    return new Money(sign === "-" ? -units : units, currency);
  }

  static zero(currency: Currency): Money {
    let zero = Money.#cache.get(currency);
    if (!zero) Money.#cache.set(currency, (zero = new Money(0n, currency)));
    return zero;
  }

  static sum(amounts: Iterable<Money>, currency: Currency): Money {
    let total = Money.zero(currency);
    for (const amount of amounts) total = total.plus(amount);
    return total;
  }

  static compare(a: Money, b: Money): number {
    a.#check(b);
    return a.units < b.units ? -1 : a.units > b.units ? 1 : 0;
  }

  plus(other: Money): Money {
    this.#check(other);
    return new Money(this.units + other.units, this.currency);
  }

  minus(other: Money): Money {
    return this.plus(other.negate());
  }

  negate(): Money {
    return new Money(-this.units, this.currency);
  }

  times(factor: number | string, rounding: Rounding = "half-even"): Money {
    const [whole, fraction = ""] = String(factor).split(".");
    return new Money(divide(this.units * BigInt(whole + fraction), 10n ** BigInt(fraction.length), rounding), this.currency);
  }

  /** Shares the amount by the ratios and loses no unit. */
  allocate(...ratios: number[]): Money[] {
    const total = BigInt(ratios.reduce((a, b) => a + b, 0));
    const shares = ratios.map((ratio) => (this.units * BigInt(ratio)) / total);
    let rest = this.units - shares.reduce((a, b) => a + b, 0n);
    const step = rest < 0n ? -1n : 1n;
    for (let i = 0; rest !== 0n; i++, rest -= step) shares[i] += step;
    return shares.map((units) => new Money(units, this.currency));
  }

  equals(other: Money): boolean {
    return this.currency === other.currency && this.units === other.units;
  }

  toString(): string {
    const places = decimals[this.currency];
    const digits = abs(this.units).toString().padStart(places + 1, "0");
    const whole = digits.slice(0, digits.length - places).replace(/\B(?=(\d{3})+(?!\d))/g, ",");
    return `${this.units < 0n ? "-" : ""}${symbols[this.currency]}${whole}${places > 0 ? "." + digits.slice(-places) : ""}`;
  }

  toJSON(): string {
    return JSON.stringify({ units: this.units.toString(), currency: this.currency });
  }

  #check(other: Money): void {
    if (other.currency !== this.currency) throw new CurrencyMismatch(this.currency, other.currency);
  }
}
