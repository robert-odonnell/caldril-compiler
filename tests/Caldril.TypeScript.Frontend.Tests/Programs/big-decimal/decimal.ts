import { Natural } from "./natural.ts";

// A signed decimal with a fixed number of fraction digits: value = units / 10^scale.
export class Decimal {
  readonly negative: boolean;
  readonly units: Natural;
  readonly scale: number;

  constructor(negative: boolean, units: Natural, scale: number) {
    this.negative = negative && !units.isZero();
    this.units = units;
    this.scale = scale;
  }

  static parse(text: string): Decimal {
    let body = text.trim();
    let negative = false;
    if (body.startsWith("-")) {
      negative = true;
      body = body.slice(1);
    }
    const point = body.indexOf(".");
    const whole = point < 0 ? body : body.slice(0, point);
    const fraction = point < 0 ? "" : body.slice(point + 1);
    if (whole.length + fraction.length === 0) {
      throw new RangeError("'" + text + "' is not a decimal number");
    }
    return new Decimal(negative, Natural.parse((whole === "" ? "0" : whole) + fraction), fraction.length);
  }

  private static tenTo(power: number): Natural {
    return Natural.fromNumber(10).power(power);
  }

  withScale(scale: number): Decimal {
    if (scale < this.scale) {
      throw new RangeError("cannot reduce the scale without rounding");
    }
    return new Decimal(this.negative, this.units.multiply(Decimal.tenTo(scale - this.scale)), scale);
  }

  negate(): Decimal {
    return new Decimal(!this.negative, this.units, this.scale);
  }

  add(other: Decimal): Decimal {
    const scale = Math.max(this.scale, other.scale);
    const a = this.withScale(scale);
    const b = other.withScale(scale);
    if (a.negative === b.negative) {
      return new Decimal(a.negative, a.units.add(b.units), scale);
    }
    const order = a.units.compare(b.units);
    if (order >= 0) {
      return new Decimal(a.negative, a.units.subtract(b.units), scale);
    }
    return new Decimal(b.negative, b.units.subtract(a.units), scale);
  }

  subtract(other: Decimal): Decimal {
    return this.add(other.negate());
  }

  multiply(other: Decimal): Decimal {
    return new Decimal(this.negative !== other.negative, this.units.multiply(other.units), this.scale + other.scale);
  }

  // The quotient to `scale` fraction digits, rounded half away from zero.
  divide(other: Decimal, scale: number): Decimal {
    if (other.units.isZero()) {
      throw new RangeError("division by zero");
    }
    // (a / 10^sa) / (b / 10^sb) = a * 10^(sb + scale + 1) / (b * 10^sa), one guard digit.
    const numerator = this.units.multiply(Decimal.tenTo(other.scale + scale + 1));
    const denominator = other.units.multiply(Decimal.tenTo(this.scale));
    const guarded = numerator.divide(denominator).quotient;
    const { quotient, remainder } = guarded.divideSmall(10);
    const rounded = remainder >= 5 ? quotient.add(Natural.ONE) : quotient;
    return new Decimal(this.negative !== other.negative, rounded, scale);
  }

  round(scale: number): Decimal {
    if (scale >= this.scale) {
      return this.withScale(scale);
    }
    const { quotient, remainder } = this.units.divide(Decimal.tenTo(this.scale - scale));
    const half = Decimal.tenTo(this.scale - scale).divideSmall(2).quotient;
    const rounded = remainder.compare(half) >= 0 ? quotient.add(Natural.ONE) : quotient;
    return new Decimal(this.negative, rounded, scale);
  }

  compare(other: Decimal): number {
    const difference = this.subtract(other);
    if (difference.units.isZero()) {
      return 0;
    }
    return difference.negative ? -1 : 1;
  }

  toString(): string {
    let digits = this.units.toString();
    if (this.scale > 0) {
      digits = digits.padStart(this.scale + 1, "0");
      digits = digits.slice(0, digits.length - this.scale) + "." + digits.slice(digits.length - this.scale);
    }
    return (this.negative ? "-" : "") + digits;
  }
}

export function sumDecimals(values: readonly Decimal[]): Decimal {
  return values.reduce((total, value) => total.add(value), Decimal.parse("0"));
}

// The square root by Newton's iteration on integers, to `scale` fraction digits,
// rounded down.
export function squareRoot(value: Decimal, scale: number): Decimal {
  if (value.negative) {
    throw new RangeError("square root of a negative number");
  }
  const widened = value.withScale(Math.max(value.scale, scale * 2));
  const padding = widened.scale % 2 === 0 ? widened : widened.withScale(widened.scale + 1);
  const target = padding.units;
  if (target.isZero()) {
    return new Decimal(false, Natural.ZERO, scale);
  }
  let guess = Natural.fromNumber(10).power(Math.ceil(target.digitCount() / 2));
  for (;;) {
    const next = guess.add(target.divide(guess).quotient).divideSmall(2).quotient;
    if (next.compare(guess) >= 0) {
      break;
    }
    guess = next;
  }
  const root = new Decimal(false, guess, padding.scale / 2);
  const extra = root.scale - scale;
  return extra > 0 ? new Decimal(false, root.units.divide(Natural.fromNumber(10).power(extra)).quotient, scale) : root.withScale(scale);
}
