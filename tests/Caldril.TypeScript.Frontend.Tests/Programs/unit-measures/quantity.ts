// Quantities carry their dimension in the type: a Length cannot be added to a
// Duration, and dividing one by the other gives a Speed. At run time a quantity is
// a plain number in the dimension's base unit.

export type Quantity<D extends string> = number & { readonly __dimension: D };

export type Length = Quantity<"length">;
export type Duration = Quantity<"duration">;
export type Mass = Quantity<"mass">;
export type Speed = Quantity<"speed">;
export type Area = Quantity<"area">;
export type Acceleration = Quantity<"acceleration">;
export type Force = Quantity<"force">;
export type Energy = Quantity<"energy">;
export type Power = Quantity<"power">;
export type Temperature = Quantity<"temperature">;

export function quantity<D extends string>(value: number): Quantity<D> {
  if (!Number.isFinite(value)) {
    throw new RangeError("a quantity must be finite");
  }
  return value as Quantity<D>;
}

export function add<D extends string>(a: Quantity<D>, b: Quantity<D>): Quantity<D> {
  return quantity<D>(a + b);
}

export function subtract<D extends string>(a: Quantity<D>, b: Quantity<D>): Quantity<D> {
  return quantity<D>(a - b);
}

export function scale<D extends string>(a: Quantity<D>, factor: number): Quantity<D> {
  return quantity<D>(a * factor);
}

export function ratio<D extends string>(a: Quantity<D>, b: Quantity<D>): number {
  if (b === 0) {
    throw new RangeError("ratio to a zero quantity");
  }
  return a / b;
}

export function sum<D extends string>(items: readonly Quantity<D>[]): Quantity<D> {
  let total = 0;
  for (const item of items) {
    total += item;
  }
  return quantity<D>(total);
}

export function largest<D extends string>(items: readonly Quantity<D>[]): Quantity<D> {
  if (items.length === 0) {
    throw new RangeError("no quantities");
  }
  return items.reduce((best, item) => (item > best ? item : best));
}

export function compare<D extends string>(a: Quantity<D>, b: Quantity<D>): number {
  return a < b ? -1 : a > b ? 1 : 0;
}

// The derived dimensions, each a product or quotient of two others.
export function speed(distance: Length, time: Duration): Speed {
  if (time === 0) {
    throw new RangeError("speed over no time");
  }
  return quantity<"speed">(distance / time);
}

export function distance(rate: Speed, time: Duration): Length {
  return quantity<"length">(rate * time);
}

export function timeToCover(length: Length, rate: Speed): Duration {
  if (rate === 0) {
    throw new RangeError("no progress at zero speed");
  }
  return quantity<"duration">(length / rate);
}

export function area(width: Length, height: Length): Area {
  return quantity<"area">(width * height);
}

export function acceleration(change: Speed, time: Duration): Acceleration {
  return quantity<"acceleration">(change / time);
}

export function force(mass: Mass, a: Acceleration): Force {
  return quantity<"force">(mass * a);
}

export function work(f: Force, over: Length): Energy {
  return quantity<"energy">(f * over);
}

export function kineticEnergy(mass: Mass, v: Speed): Energy {
  return quantity<"energy">(0.5 * mass * v * v);
}

export function power(energy: Energy, time: Duration): Power {
  return quantity<"power">(energy / time);
}
