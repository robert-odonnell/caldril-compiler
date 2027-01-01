// Number formatting and parsing use the runtime's text operations and errors.
// Pure numeric predicates live with the arithmetic helpers in math.ts.
//
// Two primitives are the VM's, and everything else here is arithmetic and the String methods:
// - a number's shortest text is `String(x)` (intrinsic 145);
// - the binary64 value nearest a decimal text is `text.parse_f64_or_nan()`,
// correctly rounded on every host.
// No host formatting or parsing is used, so each result is the same bytes natively and in WASM.
import { Error, RangeError } from "./errors.ts";
import { abs, isFinite } from "./math.ts";
import { pad, repeat, skipWhitespace, trimSides } from "./string.ts";

// ---- a number's text in a radix ----------------------------------------------------------------

// Radix 10 and nonfinite numbers use the ordinary number text.
// @caldril-difference TSD-010
export function radixText(x: number, radix: number): string {
  if (Math.floor(radix) !== radix || radix < 2 || radix > 36) {
    throw new RangeError("Number.toString radix must be an integer from 2 through 36");
  }
  if (radix === 10 || x - x !== 0) {
    return String(x);
  }
  if (Math.floor(x) !== x) {
    throw new RangeError("Number.toString with a non-decimal radix requires an integer");
  }
  return integerRadixText(x, radix);
}

// x is a finite integer and radix an integer in [2, 36].
// The quotient is computed in binary64. Above the unit-precision range each
// division places one trailing zero, even for odd radices.
function integerRadixText(x: number, radix: number): string {
  const digits = "0123456789abcdefghijklmnopqrstuvwxyz";
  let magnitude = abs(x);
  let text = "";
  while (magnitude / radix >= 9007199254740992) {
    magnitude /= radix;
    text += "0";
  }
  do {
    // Rounded subtraction and division can leave a fractional remainder
    // at large magnitudes. Its integral part selects the digit. Subtract
    // the full remainder to obtain the next quotient.
    const remainder = magnitude % radix;
    const digit = Math.trunc(remainder);
    text = digits.cut(digit, digit + 1) + text;
    magnitude = (magnitude - remainder) / radix;
  } while (magnitude > 0);
  return x < 0 ? "-" + text : text;
}

// ---- a number's text in fixed, exponential and precision notation -------------------------------
//
// Each is the exact decimal expansion of the binary64 value, rounded half away from zero at the
// digit the member keeps.

// x.toFixed(digits): `digits` digits after the point. Fixed notation applies at every finite
// magnitude (@caldril-difference TSD-015).
export function toFixed(x: number, digits: number): string {
  if (Math.trunc(digits) !== digits || digits < 0 || digits > 100) {
    throw new RangeError("Invalid digits for toFixed: use a whole number from 0 to 100.");
  }
  return decimalText(x, digits, true, false);
}

// x.toExponential(digits): one digit, the point, `digits` digits and the decimal exponent.
export function toExponential(x: number, digits: number): string {
  if (Math.trunc(digits) !== digits || digits < 0 || digits > 100) {
    throw new RangeError("Invalid digits for toExponential: use a whole number from 0 to 100.");
  }
  return decimalText(x, digits, false, false);
}

// x.toPrecision(digits): `digits` significant digits, in exponential notation when the decimal
// exponent is below -6 or at least `digits`.
export function toPrecision(x: number, digits: number): string {
  if (Math.trunc(digits) !== digits || digits < 1 || digits > 100) {
    throw new RangeError("Invalid digits for toPrecision: use a whole number from 1 to 100.");
  }
  return decimalText(x, digits, false, true);
}

// |x| is written as C * 10^-scale, exactly. First x is scaled by powers of two, which is exact,
// to an integer of at most 2^53; that integer's base-10^7 limbs (least significant first) are
// then multiplied by two (a positive binary exponent) or by five (a negative one, each halving
// being a five and one more decimal place). Every intermediate is an exact binary64 integer.
// Only limbs become text, through the number's ordinary text.
function decimalText(value: number, digits: number, fixedPoint: boolean, precision: boolean): string {
  if (value - value !== 0) {
    return String(value);
  }
  const sign = value < 0 ? "-" : "";
  let x = abs(value);
  // x = (an integer of at most 2^53) * 2^power, with the least power that makes it one.
  let power = 0;
  // Above 2^53 every value is an integer, and halving one that stays above 2^52 loses no bit:
  // 2^29 at a time while the quotient is still above 2^53, then one at a time.
  while (x > 4.835703278458517e24) {
    x = x / 536870912;
    power = power + 29;
  }
  while (x > 9007199254740992) {
    x = x / 2;
    power = power + 1;
  }
  if (x !== Math.floor(x)) {
    // A fraction: x * 2^p is an integer exactly from the least such p on. The largest q for
    // which x * 2^q is not one is found by steps of 512, 256, ... 1, each as often as it fits
    // (a product that is not an integer is below 2^52, so none overflows), and p is q + 1.
    let step = 512;
    let factor = 1.3407807929942597e154;
    while (step >= 1) {
      const scaled = x * factor;
      if (scaled !== Math.floor(scaled)) {
        x = scaled;
        power = power - step;
      } else {
        step = step / 2;
        factor = Math.sqrt(factor);
      }
    }
    x = x * 2;
    power = power - 1;
  }
  const limbs: number[] = [x % 10000000];
  x = Math.floor(x / 10000000);
  while (x > 0) {
    limbs.push(x % 10000000);
    x = Math.floor(x / 10000000);
  }
  // Multiply by 2^power, or by 5^-power with -power more decimal places, several factors at a
  // time: 2^29 or 5^12 while that many remain. A limb is below 10^7 and a carry is at most the
  // multiplier, so each product with its carry is at most 10^7 * 2^29, below 2^53, and exact.
  // Its low limb is the exact remainder, and the carry is the exact quotient of the rest.
  const scale = power < 0 ? -power : 0;
  const base = power < 0 ? 5 : 2;
  const chunk = power < 0 ? 12 : 29;
  const whole = power < 0 ? 244140625 : 536870912;
  let remaining = abs(power);
  while (remaining > 0) {
    let multiplier = whole;
    if (remaining >= chunk) {
      remaining = remaining - chunk;
    } else {
      multiplier = 1;
      while (remaining > 0) {
        multiplier = multiplier * base;
        remaining = remaining - 1;
      }
    }
    let carry = 0;
    let index = 0;
    const count = limbs.length;
    while (index < count) {
      const word = limbs[index] * multiplier + carry;
      const low = word % 10000000;
      limbs[index] = low;
      carry = (word - low) / 10000000;
      index = index + 1;
    }
    while (carry > 0) {
      const low = carry % 10000000;
      limbs.push(low);
      carry = (carry - low) / 10000000;
    }
  }
  // The coefficient's digits, most significant limb first, the others padded to seven.
  // (A limb's seven digits are the last seven of the limb plus 10^7.)
  let i = limbs.length - 1;
  let coefficient = String(limbs[i]);
  while (i > 0) {
    i = i - 1;
    coefficient = coefficient + String(limbs[i] + 10000000).cut(1, 8);
  }
  // The decimal exponent of the first digit, and the number of digits the member keeps.
  let exponent = coefficient.byte_length() - scale - 1;
  let keep = fixedPoint ? exponent + 1 + digits : precision ? digits : digits + 1;
  // Round the magnitude. Carry through trailing nines before placing the point.
  if (keep < coefficient.byte_length()) {
    if (keep >= 0 && coefficient.byte_at(keep) >= 53) {
      i = keep;
      while (i > 0 && coefficient.byte_at(i - 1) === 57) {
        i = i - 1;
      }
      if (i === 0) {
        coefficient = "1";
        exponent = exponent + 1;
      } else {
        coefficient = coefficient.cut(0, i - 1) + String(coefficient.byte_at(i - 1) - 47);
      }
    } else if (keep <= 0) {
      coefficient = "0";
      exponent = 0;
    } else {
      coefficient = coefficient.cut(0, keep);
    }
  }
  if (fixedPoint) {
    keep = exponent + 1 + digits;
  }
  coefficient = pad(coefficient, keep, "0", false);
  if (!fixedPoint && (!precision || exponent < -6 || exponent >= digits)) {
    const mantissa = coefficient.byte_length() > 1
      ? coefficient.cut(0, 1) + "." + coefficient.cut(1, coefficient.byte_length())
      : coefficient;
    return sign + mantissa + (exponent < 0 ? "e" : "e+") + String(exponent);
  }
  const point = exponent + 1;
  if (point <= 0) {
    return sign + "0." + repeat("0", -point) + coefficient;
  }
  if (point >= coefficient.byte_length()) {
    return sign + pad(coefficient, point, "0", false);
  }
  return sign + coefficient.cut(0, point) + "." + coefficient.cut(point, coefficient.byte_length());
}

// ---- the number a text spells -------------------------------------------------------------------

// parseFloat(text): white space skipped, then the longest prefix that is a decimal literal or
// "Infinity", signed; NaN when there is none.
export function parseFloat(text: string): number {
  return decimalAt(text, skipWhitespace(text), false);
}

// Number(text): the whole text, less the white space around it: 0 when nothing is left; the digits
// after an unsigned 0x, 0o or 0b prefix, in its radix; otherwise a decimal literal or "Infinity",
// signed. NaN for anything else.
export function fromString(text: string): number {
  const s = trimSides(text, true, true);
  const length = s.byte_length();
  if (length === 0) {
    return 0;
  }
  if (length > 2 && s.byte_at(0) === 48) {
    const letter = s.byte_at(1);
    if (letter === 120 || letter === 88) {
      return prefixedDigits(s, 16);
    }
    if (letter === 111 || letter === 79) {
      return prefixedDigits(s, 8);
    }
    if (letter === 98 || letter === 66) {
      return prefixedDigits(s, 2);
    }
  }
  return decimalAt(s, 0, true);
}

// The digits from byte 2 to the end of `s` in a radix that is a power of two, or NaN when one is
// not a digit of it. The value is rounded to the nearest number, ties to even: the first 53 significant
// bits are kept, the next one and whether any after it is set decide the rounding.
function prefixedDigits(s: string, radix: number): number {
  const length = s.byte_length();
  let value = 0;
  let kept = 0;
  let dropped = 0;
  let half = false;
  let more = false;
  let at = 2;
  while (at < length) {
    const digit = digitValue(s.byte_at(at));
    if (digit >= radix) {
      return NaN;
    }
    let mask = radix / 2;
    let rest = digit;
    while (mask >= 1) {
      const set = rest >= mask;
      if (set) {
        rest = rest - mask;
      }
      if (kept < 53) {
        value = value * 2 + (set ? 1 : 0);
        if (value > 0) {
          kept = kept + 1;
        }
      } else {
        if (dropped === 0) {
          half = set;
        } else if (set) {
          more = true;
        }
        dropped = dropped + 1;
      }
      mask = mask / 2;
    }
    at = at + 1;
  }
  if (half && (more || value % 2 === 1)) {
    value = value + 1;
  }
  // Past 2^1024 the value is Infinity, and stays it.
  while (dropped > 0 && isFinite(value)) {
    value = value * 2;
    dropped = dropped - 1;
  }
  return value;
}

// The decimal literal at byte offset `from`: the longest one there, or, for `whole`, the rest of
// the text exactly. The literal's digits go to the VM's parse, which rounds to nearest on every
// host. It gives NaN for a value beyond the binary64 range, and the literal's decimal exponent
// then decides between Infinity and 0.
function decimalAt(s: string, from: number, whole: boolean): number {
  const length = s.byte_length();
  let at = from;
  let negative = false;
  if (at < length) {
    const sign = s.byte_at(at);
    if (sign === 45) {
      negative = true;
      at = at + 1;
    } else if (sign === 43) {
      at = at + 1;
    }
  }
  if (s.starts_with_at("Infinity", at) && (!whole || at + 8 === length)) {
    return negative ? -Infinity : Infinity;
  }
  const start = at;
  // Integer digits, counting the significant ones (after leading zeros).
  let integerDigits = 0;
  let significant = 0;
  while (at < length) {
    const digit = s.byte_at(at);
    if (digit < 48 || digit > 57) {
      break;
    }
    if (significant > 0 || digit !== 48) {
      significant = significant + 1;
    }
    integerDigits = integerDigits + 1;
    at = at + 1;
  }
  // A fraction, counting its zeros before the first nonzero digit; the point belongs to the
  // number only beside a digit.
  let fraction = 0;
  let zeros = 0;
  if (at < length && s.byte_at(at) === 46) {
    let probe = at + 1;
    while (probe < length) {
      const digit = s.byte_at(probe);
      if (digit < 48 || digit > 57) {
        break;
      }
      if (fraction === zeros && digit === 48) {
        zeros = zeros + 1;
      }
      fraction = fraction + 1;
      probe = probe + 1;
    }
    if (integerDigits > 0 || fraction > 0) {
      at = probe;
    }
  }
  if (integerDigits === 0 && fraction === 0) {
    return NaN;
  }
  // An exponent, only with at least one digit; its value is capped, as only its size against
  // 400 matters below.
  let exponent = 0;
  let exponentSign = 1;
  if (at < length && (s.byte_at(at) === 101 || s.byte_at(at) === 69)) {
    let probe = at + 1;
    if (probe < length) {
      const sign = s.byte_at(probe);
      if (sign === 45) {
        exponentSign = -1;
        probe = probe + 1;
      } else if (sign === 43) {
        probe = probe + 1;
      }
    }
    let exponentDigits = 0;
    while (probe < length) {
      const digit = s.byte_at(probe);
      if (digit < 48 || digit > 57) {
        break;
      }
      if (exponent < length + 400) {
        exponent = exponent * 10 + (digit - 48);
      }
      exponentDigits = exponentDigits + 1;
      probe = probe + 1;
    }
    if (exponentDigits > 0) {
      at = probe;
    }
  }
  if (whole && at !== length) {
    return NaN;
  }
  let value = (start === 0 && at === length ? s : s.cut(start, at)).parse_f64_or_nan();
  if (value !== value) {
    // Out of range: the decimal exponent of the first significant digit says which way. A zero
    // is never out of range, so some digit is significant.
    exponent = exponent * exponentSign;
    exponent = significant > 0 ? significant - 1 + exponent : exponent - (zeros + 1);
    value = exponent > 0 ? Infinity : 0;
  }
  return negative ? -value : value;
}

// parseInt(text, radix): white space skipped, a sign, a 0x prefix for radix 16 or 0, then the
// longest run of digits in the radix; NaN when there is none or the radix is outside 2..36. An
// absent radix is 0. Decimal digits go to the VM's parse, so a long one rounds to nearest; in
// any other radix the value is accumulated, exact up to 2^53.
export function parseInt(text: string, radix: number): number {
  return parseInteger(text, radix, false);
}

/** @intrinsic bigint_parse */
declare function bigintParse(text: string, radix: number): bigint | number;

// The HIL accepts the full prefix in every radix. Round just once at the end.
export function parseInteger(text: string, radix: number, wide: boolean): number {
  const length = text.byte_length();
  let at = skipWhitespace(text);
  let sign = 1;
  if (at < length) {
    const lead = text.byte_at(at);
    if (lead === 45) {
      sign = -1;
      at = at + 1;
    } else if (lead === 43) {
      at = at + 1;
    }
  }
  // The radix as a 32-bit integer: NaN and the infinities are 0, anything else is truncated and
  // wrapped.
  let r = radix;
  if (r - r !== 0) {
    r = 0;
  } else {
    r = Math.trunc(r) % 4294967296;
    if (r < 0) {
      r = r + 4294967296;
    }
    if (r >= 2147483648) {
      r = r - 4294967296;
    }
  }
  let prefix = true;
  if (r === 0) {
    r = 10;
  } else {
    if (r < 2 || r > 36) {
      return NaN;
    }
    if (r !== 16) {
      prefix = false;
    }
  }
  if (prefix && at + 1 < length && text.byte_at(at) === 48 && (text.byte_at(at + 1) === 120 || text.byte_at(at + 1) === 88)) {
    at = at + 2;
    r = 16;
  }
  const start = at;
  while (at < length && digitValue(text.byte_at(at)) < r) {
    at = at + 1;
  }
  if (at === start) {
    return NaN;
  }
  if (r === 10) {
    // Only digits: out of range can only be too large.
    const decimal = text.cut(start, at).parse_f64_or_nan();
    return sign * (decimal !== decimal ? Infinity : decimal);
  }
  let value = 0;
  const lastDigit = 9007199254740992 % r;
  const lastPrefix = (9007199254740992 - lastDigit) / r;
  let index = start;
  while (index < at) {
    const digit = digitValue(text.byte_at(index));
    // Test before accumulation, or 2^53 + 1 would silently round to 2^53.
    if (value > lastPrefix || (value === lastPrefix && digit > lastDigit)) {
      if (wide) {
        let first = start;
        while (first < at && text.byte_at(first) === 48) first++;
        if (at - first > 1024) return sign * Infinity;
        const exact = bigintParse(text.cut(first, at), r);
        if (typeof exact === "bigint") return sign * Number(exact);
        throw new RangeError("Invalid integer");
      }
      throw new Error("parseInt: a value beyond 2^53 in a radix other than 10 is not supported");
    }
    value = value * r + digit;
    index = index + 1;
  }
  return sign * value;
}

// A byte's value as a digit of a radix up to 36 (0-9, a-z, A-Z), or 99.
function digitValue(byte: number): number {
  if (byte >= 48 && byte <= 57) {
    return byte - 48;
  }
  if (byte >= 97 && byte <= 122) {
    return byte - 87;
  }
  if (byte >= 65 && byte <= 90) {
    return byte - 55;
  }
  return 99;
}
