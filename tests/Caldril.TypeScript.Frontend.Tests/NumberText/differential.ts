// The number text differential (34-runtime-library-in-typescript.md, section 16): a few thousand
// deterministic inputs through every number-to-text and text-to-number member the runtime
// library implements: toFixed, toExponential, toPrecision, toString(radix), parseFloat,
// Number(string) and parseInt. expected.txt beside this file is what the program printed with
// the IR helpers (ts-phase3 at 581e87a7), before they were written in TypeScript. A later change
// to the library must print the same bytes, on the native VM and the WASM VM alike.
//
// The inputs come from one generator (Park-Miller's, whose product stays below 2^53, so it is
// exact in binary64) and from hand-written lists of boundary cases. Nothing here reads a clock
// or a random source.

let seed = 20261128;

function next(): number {
  seed = (seed * 48271) % 2147483647;
  return seed;
}

function below(n: number): number {
  return next() % n;
}

// x * 2^e by doubling or halving: exact until the result is subnormal.
function scaled(x: number, e: number): number {
  let value = x;
  let k = e;
  while (k > 0) {
    value = value * 2;
    k = k - 1;
  }
  while (k < 0) {
    value = value / 2;
    k = k + 1;
  }
  return value;
}

// A random 53-bit significand: 2^52 plus 52 random bits.
function significand(): number {
  return 4503599627370496 + next() * 2097152 + below(2097152);
}

// A value with a random significand whose binary exponent is from `low` to `high`.
function binary(low: number, high: number): number {
  const value = scaled(significand(), low + below(high - low + 1) - 52);
  return below(2) === 0 ? value : -value;
}

// A value that reads as a short decimal: up to six digits over a power of ten.
function decimal(): number {
  const powers = [1, 10, 100, 1000, 10000, 100000, 1000000];
  const value = below(1000000) / powers[below(powers.length)];
  return below(4) === 0 ? -value : value;
}

function caught(e: unknown): string {
  if (e instanceof RangeError) return "RangeError|" + e.name + "|" + e.message;
  if (e instanceof Error) return "Error|" + e.name + "|" + e.message;
  return "not an Error";
}

function fixed(x: number, digits: number): string {
  try { return x.toFixed(digits); } catch (e) { return caught(e); }
}

function exponential(x: number, digits: number): string {
  try { return x.toExponential(digits); } catch (e) { return caught(e); }
}

function precision(x: number, digits: number): string {
  try { return x.toPrecision(digits); } catch (e) { return caught(e); }
}

function radixText(x: number, radix: number): string {
  try { return x.toString(radix); } catch (e) { return caught(e); }
}

function integer(text: string, radix: number): string {
  try { return String(parseInt(text, radix)); } catch (e) { return caught(e); }
}

function format(x: number, fixedDigits: number, exponentialDigits: number, precisionDigits: number): void {
  console.log("F " + x + " " + fixedDigits + " " + fixed(x, fixedDigits));
  console.log("E " + x + " " + exponentialDigits + " " + exponential(x, exponentialDigits));
  console.log("P " + x + " " + precisionDigits + " " + precision(x, precisionDigits));
}

// ---- number to text --------------------------------------------------------------------------

const boundaries = [
  0, -0, 1, -1, 0.5, -0.5, 1.5, 2.5, -2.5, 0.05, 0.15, 0.25, 0.35, 0.45, 1.005, 2.675, 1.45, 8.345,
  9.995, 99.995, 0.000001, 0.0000001, 123.456, -123.456, 999999.5, 0.1, 0.2, 0.3, 0.7,
  123456789012345680000, 999999999999999900000, 4.35, 0.615, 10.235, 1.255,
  9007199254740991, 9007199254740992, 9007199254740992, 4503599627370496.5, 0.9999999999999999,
  1.0000000000000002, 99.99, 999.999, 9.5, 0.95, 0.095, 12345.6789, NaN, Infinity, -Infinity,
];
for (const x of boundaries) {
  for (const digits of [0, 1, 2, 20]) {
    format(x, digits, digits, digits === 0 ? 1 : digits);
  }
}
// The ends of the range, where the expansion is longest, with the fewest digits and the most.
const extremes = [5e-324, -1.7976931348623157e308, 1e100, 1e-100];
for (const x of extremes) {
  format(x, 0, 0, 1);
  format(x, 100, 100, 100);
}
console.log("F default " + (2.5).toFixed() + " " + (-1.5).toFixed() + " " + (0.4).toFixed() + " " + (1e21).toFixed());

// The digits each member refuses, and the ones at its limits.
const refused = [-1, 101, 1.5, -0.5, NaN, Infinity, -Infinity, 0, 100, 1e21, -0];
for (const digits of refused) {
  for (const x of [1.25, NaN]) {
    format(x, digits, digits, digits);
  }
}

// Short decimals, the ordinary input: every tie and near-tie of the decimal text is a binary
// fraction just above or below it.
for (let i = 0; i < 150; i++) {
  const x = decimal();
  format(x, below(8), below(8), 1 + below(12));
}

// Random significands over the middle exponents.
for (let i = 0; i < 90; i++) {
  const x = binary(-70, 80);
  format(x, below(25), below(25), 1 + below(30));
}

// Random significands over the whole range, subnormals included, and many digits.
for (let i = 0; i < 5; i++) {
  const x = binary(-1074, 1023);
  format(x, below(101), below(101), 1 + below(100));
}
for (let i = 0; i < 2; i++) {
  const x = scaled(1 + below(1000000), -1074 + below(40));
  format(x, below(101), below(101), 1 + below(100));
}

// toString(radix): integers, in every radix, to the largest values; then what it refuses.
for (let i = 0; i < 120; i++) {
  const kind = below(4);
  const magnitude = kind === 0 ? below(1000) : kind === 1 ? next() : kind === 2 ? significand() : scaled(significand(), below(below(8) === 0 ? 960 : 60));
  const x = below(3) === 0 ? -magnitude : magnitude;
  const radix = 2 + below(35);
  console.log("R " + x + " " + radix + " " + radixText(x, radix));
}
for (const radix of [10, 2, 16, 36, 1, 0, 37, 2.5, -2, NaN, Infinity, 10.5]) {
  for (const x of [0, -0, 255, -255, 0.5, -1.25, 1e21, NaN, Infinity, -Infinity]) {
    console.log("R " + x + " " + radix + " " + radixText(x, radix));
  }
}

// ---- text to number --------------------------------------------------------------------------

function digitsText(count: number): string {
  let text = "";
  for (let i = 0; i < count; i++) {
    text += below(10);
  }
  return text;
}

// The text with its white space written out, so that every case is one line of the output.
function shown(text: string, space: string, name: string): string {
  return text.includes(space) ? text.replaceAll(space, name) : text;
}

function visible(text: string): string {
  // A long text is its ends and its length: the cases with hundreds of digits stay readable.
  if (text.length > 64) {
    return visible(text.slice(0, 24)) + "<" + text.length + ">" + visible(text.slice(text.length - 24));
  }
  let result = shown(shown(shown(text, "\n", "\\n"), "\r", "\\r"), "\t", "\\t");
  result = shown(shown(result, "\u00a0", "\\u00a0"), "\u3000", "\\u3000");
  return shown(shown(result, "\ufeff", "\\ufeff"), "\u200b", "\\u200b");
}

function parse(text: string): void {
  console.log("N [" + visible(text) + "] " + parseFloat(text) + " " + Number(text) + " " + Number.parseFloat(text));
}

function parseInteger(text: string, radix: number): void {
  console.log("I [" + visible(text) + "] " + radix + " " + integer(text, radix));
}

const zeros400 = "0".repeat(400);
const nines400 = "9".repeat(400);
const written = [
  "", " ", "0", "-0", "+0", "0.0", "-0.0", ".", "+", "-", "+.", "-.", "e5", ".e5", "5.", ".5", "-.5", "+.5e1",
  "1e", "1e+", "1e-", "1e5", "1E5", "1e+5", "1e-5", "1.e5", "1.5e", "1.5e+x", "1e5e5", "1..5", "1.5.5",
  "Infinity", "-Infinity", "+Infinity", "infinity", "INFINITY", "Infinit", "Infinityx", "Infinity ", " Infinity",
  "-Infinity1", "inf", "nan", "NaN", "-nan", "0x10", "0X1F", "-0x10", "0b101", "0o17", "1_000", "1,000",
  "12px", "px12", " 12 ", "\t\n 42 \r\n", " 　7.5﻿", " 7", "7 ", "​7", "1 2",
  "--1", "+-1", "-+1", "++1", "1-", "1+1", "007", "-007.50", "00.5", "0e0", "0e999", "0e-999", "0.0e400",
  "1e308", "1.7976931348623157e308", "1.7976931348623158e308", "1.7976931348623159e308", "1.8e308", "1e309",
  "-1e309", "1e400", "-1e400", "1e99999999999999999999", "-1e99999999999999999999", "1e-99999999999999999999",
  "-1e-99999999999999999999", "0e99999999999999999999", "5e-324", "4.9e-324", "2.5e-324", "2.4703282292062328e-324",
  "2.4703282292062327e-324", "2.47e-324", "2e-324", "1e-323", "1e-324", "-1e-324", "1e-400", "-1e-400",
  "2.2250738585072014e-308", "2.2250738585072011e-308", "2.225073858507201e-308", "9007199254740993",
  "9007199254740992", "9007199254740995", "9007199254740997", "18014398509481985", "0.1", "0.30000000000000004",
  "0.1e1", "100e-2", "123456789012345678901234567890", "0.000000000000000000000000000001",
  "1" + zeros400, "0." + zeros400 + "1", "-0." + zeros400 + "1", zeros400 + "1", zeros400 + ".5", nines400,
  "-" + nines400, "0." + nines400, nines400 + "e-400", nines400 + "e-91", "1" + zeros400 + "e-400",
  "0." + zeros400 + "1e400", "0." + zeros400 + "1e401", "0." + zeros400 + "1e708", "0." + zeros400 + "1e710",
  "0." + "0".repeat(320) + "5e10", "0." + "0".repeat(307) + "22250738585072014", "1" + "0".repeat(308),
  "1" + "0".repeat(309), "17976931348623157" + "0".repeat(292), "17976931348623159" + "0".repeat(292),
  zeros400 + "e5", "0." + zeros400, "0." + zeros400 + "e999999", "1e" + nines400, "1e-" + nines400,
  "1e" + zeros400 + "5", "é", "1é", "é1", "١٢٣", "１２３", "😀", "1😀", "-", "- 1", "+ 1", ". 5", "1 .5", "1e 5",
];
for (const text of written) {
  parse(text);
}
for (const text of written) {
  parseInteger(text, 0);
  parseInteger(text, 16);
}
console.log("I absent " + parseInt("42") + " " + parseInt("0x2A") + " " + parseInt(" -17px") + " " + Number.parseInt("101", 2) + " " + Number.parseInt("z"));

// Decimal literals as they are written, with white space, signs and what may follow.
function literal(): string {
  let text = "";
  const lead = below(8);
  if (lead === 0) text += " ";
  else if (lead === 1) text += "\t\n";
  else if (lead === 2) text += " ";
  const sign = below(6);
  if (sign === 0) text += "-";
  else if (sign === 1) text += "+";
  if (below(25) === 0) {
    text += "Infinity";
  } else {
    if (below(5) > 0) {
      if (below(6) === 0) text += "00";
      text += digitsText(1 + below(below(6) === 0 ? 40 : 6));
    }
    if (below(3) > 0) {
      text += "." + digitsText(below(5) === 0 ? below(30) : below(8));
    }
    if (below(3) === 0) {
      text += below(2) === 0 ? "e" : "E";
      const exponentSign = below(4);
      if (exponentSign === 0) text += "-";
      else if (exponentSign === 1) text += "+";
      text += digitsText(below(8) === 0 ? 0 : 1 + below(3));
    }
  }
  const tail = below(10);
  if (tail === 0) text += " ";
  else if (tail === 1) text += "px";
  else if (tail === 2) text += ".5";
  else if (tail === 3) text += "e";
  return text;
}
for (let i = 0; i < 260; i++) {
  parse(literal());
}

// Any bytes at all, mostly from the characters a number uses.
const pieces = ["0", "1", "2", "5", "9", "0", ".", "e", "E", "+", "-", " ", "x", "X", "a", "f", "z", "Z", "_", "\t", "Infinity", " ", "é"];
function junk(): string {
  let text = "";
  const count = 1 + below(9);
  for (let i = 0; i < count; i++) {
    text += pieces[below(pieces.length)];
  }
  return text;
}
const radixes = [0, 2, 8, 10, 16, 36, 7, 37, 1, -1, 16.9, NaN, Infinity, 4294967312, -4294967286, 2147483664, -0];
for (let i = 0; i < 160; i++) {
  const text = junk();
  parse(text);
  parseInteger(text, radixes[below(radixes.length)]);
}

// Integers in a radix: a sign, a 0x prefix, digits up to the radix and beyond, and enough of
// them to pass 2^53, where a radix other than 10 is refused.
const digitCharacters = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
function radixLiteral(radix: number): string {
  let text = "";
  const lead = below(8);
  if (lead === 0) text += "  ";
  const sign = below(5);
  if (sign === 0) text += "-";
  else if (sign === 1) text += "+";
  if (below(6) === 0) text += below(2) === 0 ? "0x" : "0X";
  const span = below(8) === 0 ? 62 : radix < 2 || radix > 36 ? 10 : radix > 10 && below(2) === 0 ? 36 + radix - 10 : radix;
  const count = below(10) === 0 ? 20 + below(40) : 1 + below(16);
  for (let i = 0; i < count; i++) {
    const at = below(span);
    text += digitCharacters.slice(at, at + 1);
  }
  if (below(6) === 0) text += ".5";
  return text;
}
for (let i = 0; i < 260; i++) {
  const radix = radixes[below(radixes.length)];
  parseInteger(radixLiteral(radix), radix);
}
for (const text of ["1fffffffffffff", "20000000000000", "20000000000001", "-20000000000001", "3fffffffffffff",
  "11111111111111111111111111111111111111111111111111111", "100000000000000000000000000000000000000000000000000000",
  "100000000000000000000000000000000000000000000000000001", "2gosa7pa2gv", "2gosa7pa2gw", "2gosa7pa2gx", "zzzzzzzzzzz"]) {
  for (const radix of [2, 16, 36, 10, 0]) {
    parseInteger(text, radix);
  }
}

// What the library writes, it reads back.
for (let i = 0; i < 60; i++) {
  const x = i % 3 === 0 ? decimal() : binary(-60, 60);
  const digits = below(20);
  const written = i % 2 === 0 ? x.toExponential(digits) : x.toPrecision(1 + digits);
  console.log("B " + written + " " + parseFloat(written) + " " + Number(x.toFixed(digits)) + " " + parseInt(x.toFixed(0)));
}
console.log("seed " + seed);
