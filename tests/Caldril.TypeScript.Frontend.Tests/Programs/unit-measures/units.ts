import { quantity } from "./quantity.ts";
import type { Quantity } from "./quantity.ts";

// A unit converts to and from its dimension's base unit: value * factor + offset.
export interface Unit<D extends string> {
  readonly symbol: string;
  readonly factor: number;
  readonly offset: number;
  readonly dimension: D;
}

function unit<D extends string>(dimension: D, symbol: string, factor: number, offset: number = 0): Unit<D> {
  return { symbol, factor, offset, dimension };
}

export const metre = unit("length", "m", 1);
export const kilometre = unit("length", "km", 1000);
export const centimetre = unit("length", "cm", 0.01);
export const mile = unit("length", "mi", 1609.344);
export const foot = unit("length", "ft", 0.3048);
export const inch = unit("length", "in", 0.0254);

export const second = unit("duration", "s", 1);
export const minute = unit("duration", "min", 60);
export const hour = unit("duration", "h", 3600);

export const kilogram = unit("mass", "kg", 1);
export const gram = unit("mass", "g", 0.001);
export const pound = unit("mass", "lb", 0.45359237);
export const tonne = unit("mass", "t", 1000);

export const metrePerSecond = unit("speed", "m/s", 1);
export const kilometrePerHour = unit("speed", "km/h", 1000 / 3600);
export const milePerHour = unit("speed", "mph", 1609.344 / 3600);

export const squareMetre = unit("area", "m2", 1);
export const hectare = unit("area", "ha", 10000);

export const newton = unit("force", "N", 1);
export const joule = unit("energy", "J", 1);
export const kilojoule = unit("energy", "kJ", 1000);
export const kilowattHour = unit("energy", "kWh", 3600000);
export const watt = unit("power", "W", 1);
export const kilowatt = unit("power", "kW", 1000);

export const kelvin = unit("temperature", "K", 1);
export const celsius = unit("temperature", "C", 1, 273.15);
export const fahrenheit = unit("temperature", "F", 5 / 9, 459.67 * (5 / 9));

export function of<D extends string>(value: number, u: Unit<D>): Quantity<D> {
  return quantity<D>(value * u.factor + u.offset);
}

export function valueIn<D extends string>(q: Quantity<D>, u: Unit<D>): number {
  return (q - u.offset) / u.factor;
}

export function format<D extends string>(q: Quantity<D>, u: Unit<D>, digits: number = 2): string {
  return valueIn(q, u).toFixed(digits) + " " + u.symbol;
}

export function convert<D extends string>(value: number, from: Unit<D>, to: Unit<D>): number {
  return valueIn(of(value, from), to);
}

// Picks the largest unit in which the value is at least one.
export function formatBest<D extends string>(q: Quantity<D>, candidates: readonly Unit<D>[], digits: number = 2): string {
  const ordered = [...candidates].sort((a, b) => b.factor - a.factor);
  for (const candidate of ordered) {
    if (Math.abs(valueIn(q, candidate)) >= 1) {
      return format(q, candidate, digits);
    }
  }
  return format(q, ordered[ordered.length - 1], digits);
}

export class ParseError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "ParseError";
  }
}

// Parses "12.5 km" against the units of one dimension.
export function parse<D extends string>(text: string, units: readonly Unit<D>[]): Quantity<D> {
  const parts = text.trim().split(" ").filter((part) => part !== "");
  if (parts.length !== 2) {
    throw new ParseError("expected '<number> <unit>', got '" + text + "'");
  }
  const value = Number(parts[0]);
  if (!Number.isFinite(value)) {
    throw new ParseError("'" + parts[0] + "' is not a number");
  }
  const found = units.find((candidate) => candidate.symbol === parts[1]);
  if (found === undefined) {
    throw new ParseError(
      "unknown unit '" + parts[1] + "', expected one of " + units.map((candidate) => candidate.symbol).join(", "),
    );
  }
  return of(value, found);
}
