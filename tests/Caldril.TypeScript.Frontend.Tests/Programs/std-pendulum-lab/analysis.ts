import { List } from "./list.ts";
import type { Integrator } from "./integrators.ts";
import { LabError } from "./systems.ts";
import type { State, System } from "./systems.ts";
import type { Trajectory } from "./trajectory.ts";

export class NoPeriodError extends LabError {
  readonly crossings: number;

  constructor(crossings: number) {
    super(`a period needs two downward crossings of zero, the trajectory has ${crossings}`);
    this.name = "NoPeriodError";
    this.crossings = crossings;
  }
}

// The change of energy relative to the start: at the end, and the largest along the way.
export function energyDrift(trajectory: Trajectory): [number, number] {
  const initial = trajectory.energy(0);
  let largest = 0;
  for (let i = 1; i < trajectory.samples; i++) {
    largest = Math.max(largest, Math.abs(trajectory.energy(i) - initial));
  }
  const scale = Math.abs(initial);
  return [(trajectory.energy(trajectory.samples - 1) - initial) / scale, largest / scale];
}

// The cubic through two samples that also has their slopes, at s between 0 and 1.
// The slopes are given per step, not per unit of time.
function hermite(s: number, y0: number, y1: number, m0: number, m1: number): number {
  const s2 = s * s;
  const s3 = s2 * s;
  return (2 * s3 - 3 * s2 + 1) * y0 + (s3 - 2 * s2 + s) * m0 + (3 * s2 - 2 * s3) * y1 + (s3 - s2) * m1;
}

// The times at which a coordinate passes through zero going down. Between the two
// samples around a crossing the motion is taken as the Hermite cubic and bisected.
export function downwardCrossings(trajectory: Trajectory, coordinate: number): List<number> {
  const times = new List<number>();
  for (let i = 1; i < trajectory.samples; i++) {
    const before = trajectory.position(i - 1, coordinate);
    const after = trajectory.position(i, coordinate);
    if (before > 0 && after <= 0) {
      const h = trajectory.time(i) - trajectory.time(i - 1);
      const m0 = h * trajectory.velocity(i - 1, coordinate);
      const m1 = h * trajectory.velocity(i, coordinate);
      let low = 0;
      let high = 1;
      for (let round = 0; round < 50; round++) {
        const middle = (low + high) / 2;
        if (hermite(middle, before, after, m0, m1) > 0) {
          low = middle;
        } else {
          high = middle;
        }
      }
      times.add(trajectory.time(i - 1) + (h * (low + high)) / 2);
    }
  }
  return times;
}

// The mean time between successive downward crossings.
export function measuredPeriod(trajectory: Trajectory, coordinate: number): number {
  const times = downwardCrossings(trajectory, coordinate);
  const count = times.length();
  if (count < 2) {
    throw new NoPeriodError(count);
  }
  return (times.get(count - 1) - times.get(0)) / (count - 1);
}

export function separation(a: State, b: State): number {
  return Math.hypot(...a.position.map((value, i) => value - b.position[i]));
}

export interface Convergence {
  // The run with the given number of steps and the run with twice as many.
  readonly coarseRun: Trajectory;
  readonly fineRun: Trajectory;
  readonly coarse: number;
  readonly fine: number;
  // log2 of the factor the error fell by when the step was halved.
  readonly observedOrder: number;
}

// Runs the same span with `steps` steps and with twice as many, and compares the errors
// of the two final states.
export function convergence(
  method: Integrator,
  system: System,
  start: State,
  span: number,
  steps: number,
  error: (end: State) => number,
): Convergence {
  const coarseRun = method.run(system, start, span / steps, steps);
  const fineRun = method.run(system, start, span / (2 * steps), 2 * steps);
  const coarse = error(coarseRun.last);
  const fine = error(fineRun.last);
  return { coarseRun, fineRun, coarse, fine, observedOrder: Math.log2(coarse / fine) };
}
