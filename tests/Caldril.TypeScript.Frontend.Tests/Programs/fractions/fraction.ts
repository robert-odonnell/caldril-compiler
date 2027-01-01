function gcd(a: number, b: number): number {
  let x = Math.abs(a);
  let y = Math.abs(b);
  while (y !== 0) {
    const t = x % y;
    x = y;
    y = t;
  }
  return x;
}

export class Fraction {
  readonly numerator: number;
  readonly denominator: number;

  constructor(numerator: number, denominator = 1) {
    if (denominator === 0) {
      throw new RangeError("denominator cannot be zero");
    }
    if (!Number.isInteger(numerator) || !Number.isInteger(denominator)) {
      throw new TypeError(`fractions need integers, got ${numerator}/${denominator}`);
    }
    const divisor = gcd(numerator, denominator);
    const sign = denominator < 0 ? -1 : 1;
    this.numerator = (sign * numerator) / divisor;
    this.denominator = (sign * denominator) / divisor;
  }

  static readonly ZERO = new Fraction(0);
  static readonly ONE = new Fraction(1);

  static parse(text: string): Fraction {
    const parts = text.trim().split("/");
    if (parts.length > 2) {
      throw new Error(`cannot parse '${text}'`);
    }
    const numerator = parseInt(parts[0], 10);
    const denominator = parts.length === 2 ? parseInt(parts[1], 10) : 1;
    if (Number.isNaN(numerator) || Number.isNaN(denominator)) {
      throw new Error(`cannot parse '${text}'`);
    }
    return new Fraction(numerator, denominator);
  }

  add(other: Fraction): Fraction {
    return new Fraction(this.numerator * other.denominator + other.numerator * this.denominator, this.denominator * other.denominator);
  }

  subtract(other: Fraction): Fraction {
    return this.add(other.negate());
  }

  multiply(other: Fraction): Fraction {
    return new Fraction(this.numerator * other.numerator, this.denominator * other.denominator);
  }

  divide(other: Fraction): Fraction {
    if (other.numerator === 0) {
      throw new RangeError("division by zero");
    }
    return new Fraction(this.numerator * other.denominator, this.denominator * other.numerator);
  }

  negate(): Fraction {
    return new Fraction(-this.numerator, this.denominator);
  }

  reciprocal(): Fraction {
    return new Fraction(this.denominator, this.numerator);
  }

  compare(other: Fraction): number {
    return Math.sign(this.numerator * other.denominator - other.numerator * this.denominator);
  }

  equals(other: Fraction): boolean {
    return this.numerator === other.numerator && this.denominator === other.denominator;
  }

  valueOf(): number {
    return this.numerator / this.denominator;
  }

  toMixed(): string {
    const whole = Math.trunc(this.numerator / this.denominator);
    const rest = Math.abs(this.numerator % this.denominator);
    if (rest === 0) {
      return String(whole);
    }
    return whole === 0 ? this.toString() : `${whole} ${rest}/${this.denominator}`;
  }

  toString(): string {
    return this.denominator === 1 ? String(this.numerator) : `${this.numerator}/${this.denominator}`;
  }
}

export function continuedFraction(value: Fraction): number[] {
  const terms: number[] = [];
  let numerator = value.numerator;
  let denominator = value.denominator;
  while (denominator !== 0) {
    const whole = Math.floor(numerator / denominator);
    terms.push(whole);
    const rest = numerator - whole * denominator;
    numerator = denominator;
    denominator = rest;
  }
  return terms;
}

export function fromContinued(terms: number[]): Fraction {
  const last = terms.at(-1);
  if (last === undefined) throw new RangeError("Empty continued fraction");
  let result = new Fraction(last);
  for (let i = terms.length - 2; i >= 0; i--) {
    const term = terms.at(i);
    if (term === undefined) throw new RangeError("Missing term");
    result = new Fraction(term).add(result.reciprocal());
  }
  return result;
}

export function egyptian(value: Fraction): Fraction[] {
  const parts: Fraction[] = [];
  let rest = value;
  while (rest.numerator !== 0) {
    const unit = new Fraction(1, Math.ceil(rest.denominator / rest.numerator));
    parts.push(unit);
    rest = rest.subtract(unit);
  }
  return parts;
}
