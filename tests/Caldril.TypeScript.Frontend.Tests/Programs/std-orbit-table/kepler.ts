import { List } from "./list.ts";
import { normalize, radians, rotate, TAU } from "./angles.ts";
import type { Vector } from "./angles.ts";

export interface Orbit {
  readonly name: string;
  // Semi-major axis in astronomical units.
  readonly semiMajorAxis: number;
  readonly eccentricity: number;
  // Longitude of perihelion and mean longitude at the epoch, in degrees.
  readonly perihelion: number;
  readonly meanLongitude: number;
}

export interface Solution {
  readonly eccentricAnomaly: number;
  readonly iterations: number;
}

// Kepler's third law with the Sun's mass: the period in years is a^(3/2).
export function period(orbit: Orbit): number {
  return orbit.semiMajorAxis * Math.sqrt(orbit.semiMajorAxis);
}

// Solves M = E - e sin E for E by Newton's method.
export function solveKepler(meanAnomaly: number, eccentricity: number, tolerance: number): Solution {
  if (eccentricity < 0 || eccentricity >= 1) {
    throw new RangeError("eccentricity " + String(eccentricity) + " is not an ellipse");
  }
  const m = normalize(meanAnomaly);
  let e = eccentricity < 0.8 ? m : 3.141592653589793;
  let iterations = 0;
  for (;;) {
    const f = e - eccentricity * Math.sin(e) - m;
    if ((f < 0 ? -f : f) < tolerance) {
      return { eccentricAnomaly: e, iterations };
    }
    if (iterations === 50) {
      throw new Error("Kepler's equation did not converge");
    }
    e -= f / (1 - eccentricity * Math.cos(e));
    iterations++;
  }
}

export function trueAnomaly(eccentricAnomaly: number, eccentricity: number): number {
  const y = Math.sqrt(1 + eccentricity) * Math.sin(eccentricAnomaly / 2);
  const x = Math.sqrt(1 - eccentricity) * Math.cos(eccentricAnomaly / 2);
  return normalize(2 * Math.atan2(y, x));
}

export interface Position {
  readonly point: Vector;
  readonly radius: number;
  readonly trueAnomaly: number;
  readonly iterations: number;
}

// The heliocentric position `years` after the epoch, in the plane of the orbit.
export function positionAt(orbit: Orbit, years: number): Position {
  const meanMotion = TAU / period(orbit);
  const meanAnomaly = radians(orbit.meanLongitude - orbit.perihelion) + meanMotion * years;
  const solution = solveKepler(meanAnomaly, orbit.eccentricity, 1e-12);
  const e = solution.eccentricAnomaly;
  const inOrbit: Vector = {
    x: orbit.semiMajorAxis * (Math.cos(e) - orbit.eccentricity),
    y: orbit.semiMajorAxis * Math.sqrt(1 - orbit.eccentricity * orbit.eccentricity) * Math.sin(e),
  };
  return {
    point: rotate(inOrbit, radians(orbit.perihelion)),
    radius: orbit.semiMajorAxis * (1 - orbit.eccentricity * Math.cos(e)),
    trueAnomaly: trueAnomaly(e, orbit.eccentricity),
    iterations: solution.iterations,
  };
}

// Orbital speed in km/s from the vis-viva equation.
export function speed(orbit: Orbit, radius: number): number {
  return 29.7847 * Math.sqrt(2 / radius - 1 / orbit.semiMajorAxis);
}

// Samples the radius over one period and returns the samples for inspection.
export function radiusProfile(orbit: Orbit, steps: number): List<number> {
  const samples = new List<number>();
  const years = period(orbit);
  for (let i = 0; i < steps; i++) {
    samples.add(positionAt(orbit, (years * i) / steps).radius);
  }
  return samples;
}

export function extremes(samples: List<number>): { min: number; max: number; mean: number } {
  let min = samples.get(0);
  let max = samples.get(0);
  let total = 0;
  for (let i = 0; i < samples.length(); i++) {
    const value = samples.get(i);
    min = value < min ? value : min;
    max = value > max ? value : max;
    total += value;
  }
  return { min, max, mean: total / samples.length() };
}
