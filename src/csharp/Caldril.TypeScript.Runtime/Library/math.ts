// Arithmetic and numeric predicates use only VM primitives. A program that
// asks for one does not initialize the string and number formatting libraries.

// Number.isInteger: finite (x - x is NaN exactly for NaN and the infinities) with no fraction.
export function isInteger(x: number): boolean {
  return x - x === 0 && Math.floor(x) === x;
}

// Number.isSafeInteger: an integer of magnitude at most 2^53 - 1.
export function isSafeInteger(x: number): boolean {
  return isInteger(x) && abs(x) <= 9007199254740991;
}

// Number.isFinite, and the global isFinite of a number.
export function isFinite(x: number): boolean {
  return x - x === 0;
}

// Number.isNaN, and the global isNaN of a number: NaN is the one value not equal to itself.
export function isNaN(x: number): boolean {
  return x !== x;
}

// Object.is of two numbers: equal numbers whose reciprocals are equal too, which tells -0 from 0,
// or NaN twice.
export function sameNumber(left: number, right: number): boolean {
  return left === right ? 1 / left === 1 / right : left !== left && right !== right;
}

// Math.round: the nearest integer, halves toward +Infinity, so round(-2.5) is -2 and
// round(-0.5) is -0. The ceiling, less one when it lies more than a half above x; every step is
// exact.
export function round(x: number): number {
  const ceiling = Math.ceil(x);
  if (ceiling - 0.5 > x) {
    return ceiling - 1;
  }
  return ceiling;
}

// Math.sign: -1 or 1, or the argument itself for 0, -0 and NaN.
export function sign(x: number): number {
  if (x > 0) {
    return 1;
  }
  if (x < 0) {
    return -1;
  }
  return x;
}

// Math.abs. 0 - x, not -x, so that -0 becomes 0.
export function abs(x: number): number {
  if (x <= 0) {
    return 0 - x;
  }
  return x;
}

// Math.min(a, b): NaN if either is, and -0 below 0.
export function min(a: number, b: number): number {
  if (a !== a) {
    return a;
  }
  if (b !== b) {
    return b;
  }
  if (a < b) {
    return a;
  }
  if (b < a) {
    return b;
  }
  // Equal. Of two zeros, -0 is the one whose reciprocal is -Infinity.
  if (1 / a < 0) {
    return a;
  }
  return b;
}

// Math.max(a, b): NaN if either is, and 0 above -0.
export function max(a: number, b: number): number {
  if (a !== a) {
    return a;
  }
  if (b !== b) {
    return b;
  }
  if (a > b) {
    return a;
  }
  if (b > a) {
    return b;
  }
  // Equal. Of two zeros, 0 is the one whose reciprocal is Infinity.
  if (1 / a > 0) {
    return a;
  }
  return b;
}

// Math.min(...values): Infinity for none, otherwise min over the values from the left.
export function minOf(values: number[]): number {
  let result = Infinity;
  for (const value of values) {
    result = min(result, value);
  }
  return result;
}

// Math.max(...values): -Infinity for none, otherwise max over the values from the left.
export function maxOf(values: number[]): number {
  let result = -Infinity;
  for (const value of values) {
    result = max(result, value);
  }
  return result;
}

// Math.hypot: the root of the sum of squares. The values are divided by the largest, so that no
// square overflows or vanishes, and the sum is compensated (Kahan). An infinity dominates a NaN,
// wherever it stands.
export function hypot(values: number[]): number {
  let scale = 0;
  let nan = false;
  for (const value of values) {
    const size = abs(value);
    if (size === Infinity) {
      return Infinity;
    }
    if (size !== size) {
      nan = true;
    }
    if (size > scale) {
      scale = size;
    }
  }
  if (nan) {
    return NaN;
  }
  if (scale === 0) {
    return 0;
  }
  let sum = 0;
  let correction = 0;
  for (const value of values) {
    const normalized = value / scale;
    const adjusted = normalized * normalized - correction;
    const next = sum + adjusted;
    correction = (next - sum) - adjusted;
    sum = next;
  }
  return Math.sqrt(sum) * scale;
}
