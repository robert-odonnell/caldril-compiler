// Arbitrary-precision non-negative integers, stored as base-10^7 limbs, least
// significant first. A product of two limbs stays below 2^53, so every step is
// exact in a double.

const BASE = 10000000;
const BASE_DIGITS = 7;

export class Natural {
  private readonly limbs: readonly number[];

  private constructor(limbs: readonly number[]) {
    this.limbs = limbs;
  }

  static readonly ZERO = new Natural([]);
  static readonly ONE = new Natural([1]);

  private static trimmed(limbs: number[]): Natural {
    while (limbs.length > 0 && limbs[limbs.length - 1] === 0) {
      limbs.pop();
    }
    return new Natural(limbs);
  }

  static fromNumber(value: number): Natural {
    if (!Number.isSafeInteger(value) || value < 0) {
      throw new RangeError("expected a non-negative safe integer, got " + String(value));
    }
    const limbs: number[] = [];
    let rest = value;
    while (rest > 0) {
      limbs.push(rest % BASE);
      rest = Math.floor(rest / BASE);
    }
    return new Natural(limbs);
  }

  static parse(text: string): Natural {
    if (text.length === 0) {
      throw new RangeError("an empty string is not a number");
    }
    for (const ch of text) {
      if (ch < "0" || ch > "9") {
        throw new RangeError("'" + text + "' is not a natural number");
      }
    }
    const limbs: number[] = [];
    for (let end = text.length; end > 0; end -= BASE_DIGITS) {
      limbs.push(Number(text.slice(Math.max(0, end - BASE_DIGITS), end)));
    }
    return Natural.trimmed(limbs);
  }

  isZero(): boolean {
    return this.limbs.length === 0;
  }

  compare(other: Natural): number {
    if (this.limbs.length !== other.limbs.length) {
      return this.limbs.length < other.limbs.length ? -1 : 1;
    }
    for (let i = this.limbs.length - 1; i >= 0; i--) {
      const right = other.limbs.at(i);
      if (right === undefined) throw new Error("missing limb");
      if (this.limbs[i] !== right) {
        return this.limbs[i] < right ? -1 : 1;
      }
    }
    return 0;
  }

  equals(other: Natural): boolean {
    return this.compare(other) === 0;
  }

  add(other: Natural): Natural {
    const limbs: number[] = [];
    let carry = 0;
    const length = Math.max(this.limbs.length, other.limbs.length);
    for (let i = 0; i < length || carry > 0; i++) {
      const sum = (i < this.limbs.length ? this.limbs[i] : 0) + (i < other.limbs.length ? other.limbs[i] : 0) + carry;
      limbs.push(sum % BASE);
      carry = sum >= BASE ? 1 : 0;
    }
    return new Natural(limbs);
  }

  // Requires this >= other.
  subtract(other: Natural): Natural {
    if (this.compare(other) < 0) {
      throw new RangeError("the difference would be negative");
    }
    const limbs: number[] = [];
    let borrow = 0;
    for (let i = 0; i < this.limbs.length; i++) {
      let difference = this.limbs[i] - borrow - (i < other.limbs.length ? other.limbs[i] : 0);
      if (difference < 0) {
        difference += BASE;
        borrow = 1;
      } else {
        borrow = 0;
      }
      limbs.push(difference);
    }
    return Natural.trimmed(limbs);
  }

  multiply(other: Natural): Natural {
    if (this.isZero() || other.isZero()) {
      return Natural.ZERO;
    }
    const limbs = new Array<number>(this.limbs.length + other.limbs.length).fill(0);
    for (let i = 0; i < this.limbs.length; i++) {
      const factor = this.limbs[i];
      let carry = 0;
      for (let j = 0; j < other.limbs.length || carry > 0; j++) {
        const current = limbs.at(i + j);
        if (current === undefined) throw new Error("product overflow");
        const product = current + factor * (j < other.limbs.length ? other.limbs[j] : 0) + carry;
        limbs.splice(i + j, 1, product % BASE);
        carry = Math.floor(product / BASE);
      }
    }
    return Natural.trimmed(limbs);
  }

  // Division by a small number below the base.
  divideSmall(divisor: number): { quotient: Natural; remainder: number } {
    if (!Number.isInteger(divisor) || divisor <= 0 || divisor >= BASE) {
      throw new RangeError("the divisor must be between 1 and " + String(BASE - 1));
    }
    const limbs: number[] = [];
    let remainder = 0;
    for (let i = this.limbs.length - 1; i >= 0; i--) {
      const current = remainder * BASE + this.limbs[i];
      limbs.push(Math.floor(current / divisor));
      remainder = current % divisor;
    }
    return { quotient: Natural.trimmed(limbs.reverse()), remainder };
  }

  // Long division by repeated doubling: slow but simple, and exact.
  divide(divisor: Natural): { quotient: Natural; remainder: Natural } {
    if (divisor.isZero()) {
      throw new RangeError("division by zero");
    }
    let quotient = Natural.ZERO;
    let remainder: Natural = this;
    while (remainder.compare(divisor) >= 0) {
      let chunk = divisor;
      let multiple = Natural.ONE;
      for (;;) {
        const doubled = chunk.add(chunk);
        if (doubled.compare(remainder) > 0) {
          break;
        }
        chunk = doubled;
        multiple = multiple.add(multiple);
      }
      remainder = remainder.subtract(chunk);
      quotient = quotient.add(multiple);
    }
    return { quotient, remainder };
  }

  power(exponent: number): Natural {
    let result = Natural.ONE;
    let factor: Natural = this;
    let remaining = exponent;
    while (remaining > 0) {
      if (remaining % 2 === 1) {
        result = result.multiply(factor);
      }
      factor = factor.multiply(factor);
      remaining = Math.floor(remaining / 2);
    }
    return result;
  }

  digitCount(): number {
    return this.isZero() ? 1 : this.toString().length;
  }

  digitSum(): number {
    let sum = 0;
    for (const ch of this.toString()) {
      sum += Number(ch);
    }
    return sum;
  }

  toString(): string {
    if (this.limbs.length === 0) {
      return "0";
    }
    let text = String(this.limbs[this.limbs.length - 1]);
    for (let i = this.limbs.length - 2; i >= 0; i--) {
      const limb = this.limbs.at(i);
      if (limb === undefined) throw new Error("missing limb");
      text += String(limb).padStart(BASE_DIGITS, "0");
    }
    return text;
  }
}

export function gcd(a: Natural, b: Natural): Natural {
  let x = a;
  let y = b;
  while (!y.isZero()) {
    const next = x.divide(y).remainder;
    x = y;
    y = next;
  }
  return x;
}

export function factorial(n: number): Natural {
  let result = Natural.ONE;
  for (let i = 2; i <= n; i++) {
    result = result.multiply(Natural.fromNumber(i));
  }
  return result;
}

export function fibonacci(n: number): Natural {
  let a = Natural.ZERO;
  let b = Natural.ONE;
  for (let i = 0; i < n; i++) {
    const next = a.add(b);
    a = b;
    b = next;
  }
  return a;
}
