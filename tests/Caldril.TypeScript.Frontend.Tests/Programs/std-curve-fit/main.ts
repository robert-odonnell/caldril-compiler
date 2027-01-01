import { fitExponential, fitPolynomial, fitPowerLaw, FitError, Samples } from "./fit.ts";
import type { Fit } from "./fit.ts";
import { multiply, SingularSystemError, solve } from "./linear.ts";
import type { Matrix } from "./linear.ts";
import { fixed, Polynomial } from "./models.ts";
import type { Model } from "./models.ts";

function list(values: readonly number[], digits: number): string {
  return values.map((value) => fixed(value, digits)).join(" ");
}

function system(label: string, a: Matrix, b: readonly number[]): void {
  try {
    const x = solve(a, b);
    const back = multiply(a, x);
    const worst = back.reduce((most, value, index) => Math.max(most, Math.abs(value - b[index])), 0);
    console.log(`${label}: x = ${list(x, 6)}; A x = b within 1e-9: ${worst < 1e-9}`);
  } catch (error) {
    if (!(error instanceof SingularSystemError)) {
      throw error;
    }
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}

function quality<M extends Model>(fit: Fit<M>): string {
  return `R^2 ${fixed(fit.rSquared, 6)}, standard error ${fixed(fit.standardError, 4)}`;
}

// Prints what the action gives, or the fitting error that stopped it.
function attempt(label: string, action: () => string): void {
  try {
    console.log(`${label}: ${action()}`);
  } catch (error) {
    if (error instanceof FitError || error instanceof SingularSystemError) {
      console.log(`${label}: ${error.name}: ${error.message}`);
    } else {
      throw error;
    }
  }
}

console.log("-- linear systems");
system("three equations", [[2, 1, -1], [-3, -1, 2], [-2, 1, 2]], [8, -11, -3]);
system("zero in the corner", [[0, 2, 1], [1, 1, 1], [2, 1, 3]], [7, 6, 13]);
const hilbert: number[][] = [];
for (let i = 0; i < 4; i++) {
  hilbert.push([0, 1, 2, 3].map((j) => 1 / (i + j + 1)));
}
system("Hilbert matrix of 4", hilbert, hilbert.map((row) => row.reduce((sum, entry) => sum + entry, 0)));
system("third row = first + second", [[1, 2, 3], [4, 5, 6], [5, 7, 9]], [6, 15, 21]);

console.log("-- a cubic recovered from eight exact points");
const cubic = new Polynomial([7, 0.5, -3, 2]);
const exact = new Samples("cubic");
for (let x = -3; x <= 4; x++) {
  exact.add(x, cubic.predict(x));
}
const recovered = fitPolynomial(exact, 3);
console.log(`given  ${cubic.formula(6)}`);
console.log(`fitted ${recovered.model.formula(6)}`);
console.log(`${quality(recovered)}; largest residual below 1e-9: ${recovered.largestResidual() < 1e-9}`);
const line = fitPolynomial(exact, 1);
console.log(`a line through the same points: ${line.model.formula(4)}; ${quality(line)}`);

console.log("-- a noisy line, against the closed form");
let seed = 20261;
const noise = (): number => {
  seed = (seed * 48271) % 2147483647;
  return seed / 2147483647 - 0.5;
};
const noisy = new Samples("noisy line");
for (let x = 1; x <= 12; x++) {
  noisy.add(x, 3 + 2 * x + noise());
}
const straight = fitPolynomial(noisy, 1);
let sumX = 0;
let sumY = 0;
let sumXX = 0;
let sumXY = 0;
for (let i = 0; i < noisy.count; i++) {
  sumX += noisy.x(i);
  sumY += noisy.y(i);
  sumXX += noisy.x(i) * noisy.x(i);
  sumXY += noisy.x(i) * noisy.y(i);
}
const slope = (noisy.count * sumXY - sumX * sumY) / (noisy.count * sumXX - sumX * sumX);
const intercept = (sumY - slope * sumX) / noisy.count;
const [fittedIntercept, fittedSlope] = straight.model.coefficients;
console.log(`fitted ${straight.model.formula(6)}; ${quality(straight)}`);
console.log(
  `closed form: slope ${fixed(slope, 6)}, intercept ${fixed(intercept, 6)}; agrees within 1e-9: ` +
    String(Math.abs(slope - fittedSlope) < 1e-9 && Math.abs(intercept - fittedIntercept) < 1e-9),
);
let residualSum = 0;
for (let i = 0; i < straight.residuals.length(); i++) {
  residualSum += straight.residuals.get(i);
}
console.log(`residuals sum to zero within 1e-9: ${Math.abs(residualSum) < 1e-9}`);

console.log("-- a thrown ball: height in metres every quarter second");
const heights = [1.5, 4.19, 6.27, 7.74, 8.6, 8.84, 8.46, 7.48, 5.88];
const ball = Samples.of("ball", heights.map((height, index): [number, number] => [index * 0.25, height]));
const arc = fitPolynomial(ball, 2);
const [launchHeight, launchSpeed, halfGravity] = arc.model.coefficients;
const apexTime = -launchSpeed / (2 * halfGravity);
console.log(`fitted ${arc.model.formula(4)}; ${quality(arc)}`);
const gravity = fixed(-2 * halfGravity, 2);
console.log(`launched from ${fixed(launchHeight, 2)} m at ${fixed(launchSpeed, 2)} m/s; g = ${gravity} m/s^2`);
console.log(
  `apex ${fixed(arc.model.predict(apexTime), 2)} m at ${fixed(apexTime, 3)} s, where the slope is ` +
    fixed(arc.model.derivative().predict(apexTime), 6),
);
console.log(`residuals in cm: ${heights.map((_, index) => fixed(arc.residuals.get(index) * 100, 1)).join(" ")}`);

console.log("-- exponential growth and decay");
const growth = new Samples("growth");
for (let x = 0; x <= 5; x++) {
  growth.add(x, 3 * Math.exp(0.4 * x));
}
const grown = fitExponential(growth);
console.log(`exact data from 3 e^(0.4 x): fitted ${grown.model.formula(6)}; ${quality(grown)}`);
const counts = [1000, 794, 631, 501, 398, 316, 251];
const decay = Samples.of("decay", counts.map((count, index): [number, number] => [index * 10, count]));
const decayed = fitExponential(decay);
console.log(`counts every 10 minutes: fitted ${decayed.model.formula(5)}; ${quality(decayed)}`);
console.log(
  `half-life ${fixed(decayed.model.doublingDistance, 2)} minutes; after an hour ` +
    `${fixed(decayed.model.predict(60), 1)} counts, after two ${fixed(decayed.model.predict(120), 1)}`,
);

console.log("-- a power law: orbital period in years against distance in au");
const planets: [string, number, number][] = [
  ["Mercury", 0.387, 0.241], ["Venus", 0.723, 0.615], ["Earth", 1, 1], ["Mars", 1.524, 1.881],
  ["Jupiter", 5.203, 11.862], ["Saturn", 9.537, 29.457], ["Uranus", 19.191, 84.011], ["Neptune", 30.069, 164.79],
];
const orbits = Samples.of("orbits", planets.map((planet): [number, number] => [planet[1], planet[2]]));
const kepler = fitPowerLaw(orbits);
console.log(`fitted ${kepler.model.formula(4)}; ${quality(kepler)}`);
console.log(`Kepler's exponent is 1.5: off by ${fixed(Math.abs(kepler.model.exponent - 1.5), 4)}`);
let worst = 0;
planets.forEach((_, index) => {
  if (Math.abs(kepler.residuals.get(index)) > Math.abs(kepler.residuals.get(worst))) {
    worst = index;
  }
});
console.log(`largest miss: ${planets[worst][0]}, by ${fixed(kepler.largestResidual(), 3)} years`);
const ceres = fixed(kepler.model.predict(2.77), 2);
console.log(`Ceres at 2.77 au: ${ceres} years; Pluto at 39.48 au: ${fixed(kepler.model.predict(39.48), 1)}`);

console.log("-- which model for the decay counts?");
attempt("line        ", () => quality(fitPolynomial(decay, 1)));
attempt("parabola    ", () => quality(fitPolynomial(decay, 2)));
attempt("cubic       ", () => quality(fitPolynomial(decay, 3)));
attempt("exponential ", () => quality(fitExponential(decay)));
attempt("power law   ", () => quality(fitPowerLaw(decay)));

console.log("-- fits that are refused");
const twoColumns = Samples.of("two columns", [[1, 2], [1, 3], [2, 5], [2, 4], [1, 2.5], [2, 4.5]]);
attempt("a line through two columns of points", () => fitPolynomial(twoColumns, 1).model.formula(4));
attempt("a parabola through them", () => fitPolynomial(twoColumns, 2).model.formula(4));
attempt("a cubic through the ball's first three points", () =>
  fitPolynomial(Samples.of("three points", [[0, 1.5], [0.25, 4.19], [0.5, 6.27]]), 3).model.formula(4),
);
const dip = Samples.of("dip", [[0, 4], [1, 2], [2, 0], [3, 1]]);
attempt("an exponential through a zero", () => fitExponential(dip).model.formula(4));
attempt("a degree of 1.5", () => fitPolynomial(ball, 1.5).model.formula(4));
