import { List } from "./list.ts";
import { solve } from "./linear.ts";
import { Exponential, Polynomial, PowerLaw } from "./models.ts";
import type { Model } from "./models.ts";

export class FitError extends Error {
  readonly samples: string;

  constructor(samples: string, message: string) {
    super(`${samples}: ${message}`);
    this.name = "FitError";
    this.samples = samples;
  }
}

// Paired observations, held in two lists.
export class Samples {
  readonly label: string;
  private readonly xs = new List<number>();
  private readonly ys = new List<number>();

  constructor(label: string) {
    this.label = label;
  }

  static of(label: string, points: readonly (readonly [number, number])[]): Samples {
    const samples = new Samples(label);
    for (const [x, y] of points) {
      samples.add(x, y);
    }
    return samples;
  }

  add(x: number, y: number): void {
    this.xs.add(x);
    this.ys.add(y);
  }

  get count(): number {
    return this.xs.length();
  }

  x(index: number): number {
    return this.xs.get(index);
  }

  y(index: number): number {
    return this.ys.get(index);
  }

  meanY(): number {
    let sum = 0;
    for (let i = 0; i < this.count; i++) {
      sum += this.y(i);
    }
    return sum / this.count;
  }

  // The same observations, each put through a function that gives the new x and y.
  transformed(change: (x: number, y: number, index: number) => readonly [number, number]): Samples {
    const out = new Samples(this.label);
    for (let i = 0; i < this.count; i++) {
      const [x, y] = change(this.x(i), this.y(i), i);
      out.add(x, y);
    }
    return out;
  }
}

// A model fitted to samples, with what is left over.
export class Fit<M extends Model> {
  readonly model: M;
  readonly samples: Samples;
  // Observed minus predicted, one per sample.
  readonly residuals = new List<number>();
  private readonly squaredError: number;
  private readonly squaredTotal: number;

  constructor(model: M, samples: Samples) {
    this.model = model;
    this.samples = samples;
    const mean = samples.meanY();
    let error = 0;
    let total = 0;
    for (let i = 0; i < samples.count; i++) {
      const residual = samples.y(i) - model.predict(samples.x(i));
      this.residuals.add(residual);
      error += residual * residual;
      total += (samples.y(i) - mean) * (samples.y(i) - mean);
    }
    this.squaredError = error;
    this.squaredTotal = total;
  }

  get rSquared(): number {
    return 1 - this.squaredError / this.squaredTotal;
  }

  // The residual standard error: the spread of the residuals, allowing for the fitted parameters.
  get standardError(): number {
    const free = this.samples.count - this.model.parameterCount();
    return free > 0 ? Math.sqrt(this.squaredError / free) : 0;
  }

  largestResidual(): number {
    let largest = 0;
    for (let i = 0; i < this.residuals.length(); i++) {
      largest = Math.max(largest, Math.abs(this.residuals.get(i)));
    }
    return largest;
  }
}

function coefficientsOf(samples: Samples, degree: number): number[] {
  if (!Number.isInteger(degree) || degree < 0) {
    throw new FitError(samples.label, `a degree of ${degree} is not possible`);
  }
  if (samples.count <= degree) {
    throw new FitError(samples.label, `degree ${degree} needs ${degree + 1} points, there are ${samples.count}`);
  }
  // Normal equations: the sums of x^(j+k) on the left, of x^j y on the right.
  const powerSums: number[] = [];
  const moments: number[] = [];
  for (let p = 0; p <= 2 * degree; p++) {
    powerSums.push(0);
    if (p <= degree) {
      moments.push(0);
    }
  }
  for (let i = 0; i < samples.count; i++) {
    let power = 1;
    for (let p = 0; p <= 2 * degree; p++) {
      powerSums[p] += power;
      if (p <= degree) {
        moments[p] += power * samples.y(i);
      }
      power *= samples.x(i);
    }
  }
  const matrix: number[][] = [];
  for (let j = 0; j <= degree; j++) {
    matrix.push(powerSums.slice(j, j + degree + 1));
  }
  return solve(matrix, moments);
}

// Least squares for a polynomial of the given degree.
export function fitPolynomial(samples: Samples, degree: number): Fit<Polynomial> {
  return new Fit(new Polynomial(coefficientsOf(samples, degree)), samples);
}

function logOf(samples: Samples, what: string, value: number, index: number): number {
  if (!(value > 0)) {
    throw new FitError(samples.label, `${what} of point ${index + 1} is not positive, so it has no logarithm`);
  }
  return Math.log(value);
}

// y = a e^(b x) is a line in (x, ln y): fit that line, then undo the logarithm.
export function fitExponential(samples: Samples): Fit<Exponential> {
  const line = samples.transformed((x, y, index) => [x, logOf(samples, "y", y, index)]);
  const [intercept, slope] = coefficientsOf(line, 1);
  return new Fit(new Exponential(Math.exp(intercept), slope), samples);
}

// y = a x^b is a line in (ln x, ln y).
export function fitPowerLaw(samples: Samples): Fit<PowerLaw> {
  const log = (what: string, value: number, index: number): number => logOf(samples, what, value, index);
  const line = samples.transformed((x, y, index) => [log("x", x, index), log("y", y, index)]);
  const [intercept, slope] = coefficientsOf(line, 1);
  return new Fit(new PowerLaw(Math.exp(intercept), slope), samples);
}
