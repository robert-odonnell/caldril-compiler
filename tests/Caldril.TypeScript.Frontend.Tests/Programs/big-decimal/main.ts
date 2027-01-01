import { Decimal, squareRoot, sumDecimals } from "./decimal.ts";
import { factorial, fibonacci, gcd, Natural } from "./natural.ts";

const n = (text: string): Natural => Natural.parse(text);
const d = (text: string): Decimal => Decimal.parse(text);

console.log("-- naturals");
const a = n("123456789012345678901234567890");
const b = n("987654321098765432109876543210");
console.log("a + b = " + a.add(b).toString());
console.log("b - a = " + b.subtract(a).toString());
console.log("a * b = " + a.multiply(b).toString());
const division = b.divide(a);
console.log("b / a = " + division.quotient.toString() + " remainder " + division.remainder.toString());
console.log("check: " + String(division.quotient.multiply(a).add(division.remainder).equals(b)));
console.log("gcd(a, b) = " + gcd(a, b).toString());
console.log("2^200 = " + Natural.fromNumber(2).power(200).toString());
console.log("9999999 + 1 = " + n("9999999").add(Natural.ONE).toString() + ", 10^14 - 1 = " + n("100000000000000").subtract(Natural.ONE).toString());
console.log("leading zeros: " + n("000000000000042").toString() + ", zero: " + n("0000").toString() + ", " + String(n("0").isZero()));
console.log("compare: " + [a.compare(b), b.compare(a), a.compare(a), n("10000000").compare(n("9999999"))].join(" "));
const small = n("1000000007").divideSmall(97);
console.log("1000000007 / 97 = " + small.quotient.toString() + " remainder " + String(small.remainder));

console.log("-- factorials and Fibonacci numbers");
const f30 = factorial(30);
console.log("30! = " + f30.toString());
const f100 = factorial(100);
console.log("100! has " + String(f100.digitCount()) + " digits, digit sum " + String(f100.digitSum()) + ", ends " + f100.toString().slice(-26));
console.log("100! / 98! = " + f100.divide(factorial(98)).quotient.toString());
console.log("F(100) = " + fibonacci(100).toString());
const f300 = fibonacci(300);
console.log("F(300) = " + f300.toString());
console.log("F(299) + F(298) = F(300): " + String(fibonacci(299).add(fibonacci(298)).equals(f300)));
console.log("gcd(F(300), F(200)) = F(100): " + String(gcd(f300, fibonacci(200)).equals(fibonacci(100))));
let firstLong = 0;
while (fibonacci(firstLong).digitCount() < 20) {
  firstLong++;
}
console.log("first Fibonacci number with 20 digits: F(" + String(firstLong) + ")");

console.log("-- decimals");
console.log("0.1 + 0.2 = " + d("0.1").add(d("0.2")).toString() + " (binary floating point gives " + String(0.1 + 0.2) + ")");
console.log("1.005 * 100 = " + d("1.005").multiply(d("100")).toString());
console.log("12.5 - 20.75 = " + d("12.5").subtract(d("20.75")).toString() + ", -3.2 + 3.20 = " + d("-3.2").add(d("3.20")).toString());
console.log("-1.5 * -2.25 = " + d("-1.5").multiply(d("-2.25")).toString() + ", 0.001 * -4 = " + d("0.001").multiply(d("-4")).toString());
console.log("1 / 3 = " + d("1").divide(d("3"), 30).toString());
console.log("2 / 3 = " + d("2").divide(d("3"), 10).toString() + ", -1 / 8 = " + d("-1").divide(d("8"), 2).toString() + ", 22 / 7 = " + d("22").divide(d("7"), 12).toString());
console.log("rounding 2.345: " + [3, 2, 1, 0].map((scale) => d("2.345").round(scale).toString()).join(" ") + "; -0.995 to 2: " + d("-0.995").round(2).toString());
console.log("compare: " + [d("1.50").compare(d("1.5")), d("-2").compare(d("1")), d("0.3").compare(d("0.29"))].join(" "));
console.log("sqrt(2) = " + squareRoot(d("2"), 40).toString());
console.log("sqrt(0.0625) = " + squareRoot(d("0.0625"), 4).toString() + ", sqrt(152.2756) = " + squareRoot(d("152.2756"), 2).toString() + ", sqrt(0) = " + squareRoot(d("0"), 2).toString());

console.log("-- an invoice");
const lines: [string, string, string][] = [
  ["widget", "19.99", "3"],
  ["gasket", "0.335", "120"],
  ["freight", "42.50", "1"],
  ["rebate", "-7.25", "2"],
];
const totals = lines.map(([, price, quantity]) => d(price).multiply(d(quantity)));
lines.forEach(([name, price, quantity], index) => {
  const total = totals.at(index);
  if (total === undefined) throw new Error("missing line total");
  console.log("  " + name.padEnd(8) + quantity.padStart(4) + " x " + price.padStart(7) + " = " + total.round(2).toString().padStart(8));
});
const net = sumDecimals(totals);
const tax = net.multiply(d("0.0825")).round(2);
console.log("  net " + net.round(2).toString() + ", tax " + tax.toString() + ", gross " + net.add(tax).round(2).toString());
console.log("  split three ways: " + net.add(tax).divide(d("3"), 2).toString() + " each");

console.log("-- compound interest, exactly");
let balance = d("1000");
const rate = d("1.0375");
for (let year = 1; year <= 10; year++) {
  balance = balance.multiply(rate);
}
console.log("1000 at 3.75% for 10 years = " + balance.round(2).toString() + " (" + String(balance.scale) + " exact fraction digits)");

console.log("-- errors");
for (const attempt of [
  () => n("12a4").toString(),
  () => n("").toString(),
  () => a.subtract(b).toString(),
  () => a.divide(Natural.ZERO).quotient.toString(),
  () => Natural.fromNumber(-1).toString(),
  () => d(".").toString(),
  () => d("1").divide(d("0.0"), 2).toString(),
  () => squareRoot(d("-4"), 2).toString(),
]) {
  try {
    console.log("unexpected: " + attempt());
  } catch (error) {
    console.log("refused: " + (error instanceof RangeError ? error.message : "?"));
  }
}
