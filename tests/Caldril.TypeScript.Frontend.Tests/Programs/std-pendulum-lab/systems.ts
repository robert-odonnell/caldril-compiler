export class LabError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "LabError";
  }
}

// A quantity outside the range a formula or a model covers.
export class DomainError extends LabError {
  readonly quantity: string;
  readonly value: number;

  constructor(quantity: string, value: number, rule: string) {
    super(`${quantity} ${rule}, got ${value.toFixed(4)}`);
    this.name = "DomainError";
    this.quantity = quantity;
    this.value = value;
  }
}

export class State {
  readonly time: number;
  readonly position: readonly number[];
  readonly velocity: readonly number[];

  constructor(time: number, position: readonly number[], velocity: readonly number[]) {
    this.time = time;
    this.position = position;
    this.velocity = velocity;
  }
}

// A system of second-order equations: the acceleration of every coordinate from the
// positions and velocities, and the energy the exact motion conserves (or loses to friction).
export interface System {
  readonly name: string;
  // False when the force depends on the velocity.
  readonly conservative: boolean;
  acceleration(position: readonly number[], velocity: readonly number[]): number[];
  energy(state: State): number;
}

// The arithmetic-geometric mean of two positive numbers.
export function agm(a: number, b: number): number {
  if (!(a > 0) || !(b > 0)) {
    throw new DomainError("an argument of the arithmetic-geometric mean", Math.min(a, b), "must be positive");
  }
  let high = Math.max(a, b);
  let low = Math.min(a, b);
  for (let round = 0; round < 40 && high - low > 1e-15 * high; round++) {
    const mean = (high + low) / 2;
    low = Math.sqrt(high * low);
    high = mean;
  }
  return (high + low) / 2;
}

// A rigid pendulum: the angle from the vertical, in radians.
export class Pendulum implements System {
  readonly name = "pendulum";
  readonly conservative = true;
  // The angular frequency of small swings, sqrt(g / L).
  readonly omega: number;

  constructor(gravity: number, length: number) {
    if (!(gravity > 0) || !(length > 0)) {
      throw new DomainError("gravity and length", Math.min(gravity, length), "must be positive");
    }
    this.omega = Math.sqrt(gravity / length);
  }

  acceleration(position: readonly number[]): number[] {
    return [-this.omega * this.omega * Math.sin(position[0])];
  }

  energy(state: State): number {
    const speed = state.velocity[0];
    return (speed * speed) / 2 + this.omega * this.omega * (1 - Math.cos(state.position[0]));
  }

  release(amplitude: number): State {
    return new State(0, [amplitude], [0]);
  }

  get smallAnglePeriod(): number {
    return (2 * Math.PI) / this.omega;
  }

  // The period of a swing of any amplitude short of upright: the small-angle period
  // divided by the arithmetic-geometric mean of 1 and cos(amplitude / 2).
  exactPeriod(amplitude: number): number {
    if (!(amplitude > 0) || !(amplitude < Math.PI)) {
      throw new DomainError("the amplitude", amplitude, "must lie strictly between 0 and pi");
    }
    return this.smallAnglePeriod / agm(1, Math.cos(amplitude / 2));
  }
}

// A mass on a spring with friction: x'' = -stiffness x - damping x'.
export class DampedOscillator implements System {
  readonly name = "damped oscillator";
  readonly conservative = false;
  readonly stiffness: number;
  readonly damping: number;

  constructor(stiffness: number, damping: number) {
    this.stiffness = stiffness;
    this.damping = damping;
  }

  acceleration(position: readonly number[], velocity: readonly number[]): number[] {
    return [-this.stiffness * position[0] - this.damping * velocity[0]];
  }

  energy(state: State): number {
    const x = state.position[0];
    const v = state.velocity[0];
    return (v * v) / 2 + (this.stiffness * x * x) / 2;
  }

  // The motion released from x = 1 at rest, in closed form; underdamped springs only.
  exact(time: number): State {
    const squared = this.stiffness - (this.damping * this.damping) / 4;
    if (!(squared > 0)) {
      throw new DomainError("the damping", this.damping, `must stay below ${(2 * Math.sqrt(this.stiffness)).toFixed(4)} to oscillate`);
    }
    const frequency = Math.sqrt(squared);
    const decay = Math.exp((-this.damping * time) / 2);
    const phase = frequency * time;
    const x = decay * (Math.cos(phase) + (this.damping / (2 * frequency)) * Math.sin(phase));
    const v = (-decay * this.stiffness * Math.sin(phase)) / frequency;
    return new State(time, [x], [v]);
  }
}

// A light body around a fixed heavy one, in the plane of the orbit: r'' = -mu r / |r|^3.
export class TwoBody implements System {
  readonly name = "two-body orbit";
  readonly conservative = true;
  readonly mu: number;

  constructor(mu: number) {
    this.mu = mu;
  }

  acceleration(position: readonly number[]): number[] {
    const [x, y] = position;
    const r = Math.hypot(x, y);
    const pull = -this.mu / (r * r * r);
    return [pull * x, pull * y];
  }

  energy(state: State): number {
    const [vx, vy] = state.velocity;
    return (vx * vx + vy * vy) / 2 - this.mu / Math.hypot(...state.position);
  }

  angularMomentum(state: State): number {
    return state.position[0] * state.velocity[1] - state.position[1] * state.velocity[0];
  }

  // The closest point of an orbit with the given semi-major axis and eccentricity.
  periapsis(axis: number, eccentricity: number): State {
    if (!(eccentricity >= 0) || !(eccentricity < 1)) {
      throw new DomainError("the eccentricity", eccentricity, "must be at least 0 and below 1");
    }
    const speed = Math.sqrt((this.mu * (1 + eccentricity)) / (axis * (1 - eccentricity)));
    return new State(0, [axis * (1 - eccentricity), 0], [0, speed]);
  }

  period(axis: number): number {
    return 2 * Math.PI * Math.sqrt((axis * axis * axis) / this.mu);
  }
}
