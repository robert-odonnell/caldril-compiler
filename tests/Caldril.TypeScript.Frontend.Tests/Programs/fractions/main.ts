import { Fraction, continuedFraction, egyptian, fromContinued } from "./fraction.ts";

const half = new Fraction(1, 2);
const third = new Fraction(1, 3);
console.log(`1/2 + 1/3 = ${half.add(third)}`);
console.log(`1/2 - 1/3 = ${half.subtract(third)}`);
console.log(`1/2 * 1/3 = ${half.multiply(third)}`);
console.log(`1/2 / 1/3 = ${half.divide(third)} = ${half.divide(third).toMixed()}`);
console.log(`normalised: ${new Fraction(6, -8)} ${new Fraction(-10, -4)} ${new Fraction(0, 5)}`);
console.log(`compare 2/3 and 3/5: ${new Fraction(2, 3).compare(new Fraction(3, 5))}`);
console.log(`equals 2/4 and 1/2: ${new Fraction(2, 4).equals(half)}`);

let harmonic = Fraction.ZERO;
const sums: string[] = [];
for (let n = 1; n <= 10; n++) {
  harmonic = harmonic.add(new Fraction(1, n));
  sums.push(harmonic.toString());
}
console.log(`harmonic numbers: ${sums.join(", ")}`);
console.log(`H(10) as decimal: ${harmonic.valueOf()}`);

const values = ["3/4", "-7/3", "5", "22/7", "355/113", " 10/4 "].map((text) => Fraction.parse(text));
values.sort((a, b) => a.compare(b));
console.log(`sorted: ${values.join("  ")}`);
console.log(`mixed: ${values.map((f) => f.toMixed()).join(" | ")}`);

const terms = continuedFraction(new Fraction(415, 93));
console.log(`415/93 = [${terms.join("; ")}] = ${fromContinued(terms)}`);
const piTerms = continuedFraction(new Fraction(103993, 33102));
const convergents: string[] = [];
for (let i = 1; i <= piTerms.length; i++) {
  convergents.push(fromContinued(piTerms.slice(0, i)).toString());
}
console.log(`pi convergents: ${convergents.join(", ")}`);

let sqrt2 = Fraction.ONE;
const steps: string[] = [];
for (let i = 0; i < 6; i++) {
  sqrt2 = Fraction.ONE.add(Fraction.ONE.divide(Fraction.ONE.add(sqrt2)));
  steps.push(`${sqrt2} (${Math.abs(sqrt2.valueOf() - Math.SQRT2).toExponential(2)})`);
}
console.log(`sqrt(2): ${steps.join(", ")}`);

for (const f of [new Fraction(4, 13), new Fraction(5, 6), new Fraction(7, 15)]) {
  console.log(`${f} = ${egyptian(f).join(" + ")}`);
}

for (const attempt of [() => new Fraction(1, 0), () => half.divide(Fraction.ZERO), () => new Fraction(1.5, 2), () => Fraction.parse("1/2/3")]) {
  try {
    console.log(`unexpected ${attempt()}`);
  } catch (e) {
    if (e instanceof Error) {
      console.log(`${e.name}: ${e.message}`);
    }
  }
}
