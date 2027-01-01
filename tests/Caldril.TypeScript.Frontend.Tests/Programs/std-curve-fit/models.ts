// A number in fixed notation. A value that rounds to zero is written without a minus sign.
export function fixed(value: number, digits: number): string {
  const text = value.toFixed(digits);
  return Number(text) === 0 ? (0).toFixed(digits) : text;
}

// A curve y = f(x) with fitted parameters.
export abstract class Model {
  abstract parameterCount(): number;
  abstract predict(x: number): number;
  abstract formula(digits: number): string;
}

export class Polynomial extends Model {
  // The constant term first.
  readonly coefficients: readonly number[];

  constructor(coefficients: readonly number[]) {
    super();
    this.coefficients = coefficients;
  }

  get degree(): number {
    return this.coefficients.length - 1;
  }

  parameterCount(): number {
    return this.coefficients.length;
  }

  // Horner's rule.
  predict(x: number): number {
    let value = 0;
    for (let i = this.coefficients.length - 1; i >= 0; i--) {
      value = value * x + this.coefficients[i];
    }
    return value;
  }

  derivative(): Polynomial {
    return new Polynomial(this.coefficients.slice(1).map((coefficient, index) => coefficient * (index + 1)));
  }

  formula(digits: number): string {
    let text = "";
    for (let power = this.degree; power >= 0; power--) {
      const term = fixed(this.coefficients[power], digits);
      const negative = term.startsWith("-");
      const size = negative ? term.slice(1) : term;
      const variable = power === 0 ? "" : power === 1 ? " x" : ` x^${power}`;
      text += (text === "" ? (negative ? "-" : "") : negative ? " - " : " + ") + size + variable;
    }
    return text;
  }
}

// y = scale * e^(rate * x)
export class Exponential extends Model {
  readonly scale: number;
  readonly rate: number;

  constructor(scale: number, rate: number) {
    super();
    this.scale = scale;
    this.rate = rate;
  }

  parameterCount(): number {
    return 2;
  }

  predict(x: number): number {
    return this.scale * Math.exp(this.rate * x);
  }

  // The x distance over which y doubles (or halves, for a negative rate).
  get doublingDistance(): number {
    return Math.log(2) / Math.abs(this.rate);
  }

  formula(digits: number): string {
    return `${fixed(this.scale, digits)} e^(${fixed(this.rate, digits)} x)`;
  }
}

// y = scale * x^exponent, for x > 0
export class PowerLaw extends Model {
  readonly scale: number;
  readonly exponent: number;

  constructor(scale: number, exponent: number) {
    super();
    this.scale = scale;
    this.exponent = exponent;
  }

  parameterCount(): number {
    return 2;
  }

  predict(x: number): number {
    return this.scale * Math.exp(this.exponent * Math.log(x));
  }

  formula(digits: number): string {
    return `${fixed(this.scale, digits)} x^${fixed(this.exponent, digits)}`;
  }
}
