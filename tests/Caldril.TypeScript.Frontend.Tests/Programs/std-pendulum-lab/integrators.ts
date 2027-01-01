import { LabError, State } from "./systems.ts";
import type { System } from "./systems.ts";
import { Trajectory } from "./trajectory.ts";

export class StepError extends LabError {
  readonly step: number;
  readonly steps: number;

  constructor(step: number, steps: number) {
    super(`${steps} steps of ${step.toFixed(3)}: a run needs a positive step and a whole number of steps`);
    this.name = "StepError";
    this.step = step;
    this.steps = steps;
  }
}

type Vector = readonly number[];

// base + scale * direction, coordinate by coordinate.
function shifted(base: Vector, direction: Vector, scale: number): number[] {
  return base.map((value, i) => value + scale * direction[i]);
}

export abstract class Integrator {
  abstract readonly name: string;
  // The power of the step that the error of a whole run falls with.
  abstract readonly order: number;
  // Force evaluations per step.
  abstract readonly evaluations: number;

  protected abstract advance(system: System, position: Vector, velocity: Vector, h: number): [number[], number[]];

  // Takes `steps` steps of size h from the start and keeps every state.
  run(system: System, start: State, h: number, steps: number): Trajectory {
    if (!(h > 0) || !Number.isInteger(steps) || steps < 1) {
      throw new StepError(h, steps);
    }
    const trajectory = new Trajectory(system, this.name, h);
    let state = start;
    trajectory.record(state);
    for (let i = 1; i <= steps; i++) {
      const [position, velocity] = this.advance(system, state.position, state.velocity, h);
      state = new State(start.time + i * h, position, velocity);
      trajectory.record(state);
    }
    return trajectory;
  }
}

export class ExplicitEuler extends Integrator {
  override readonly name = "euler";
  override readonly order = 1;
  override readonly evaluations = 1;

  protected override advance(system: System, position: Vector, velocity: Vector, h: number): [number[], number[]] {
    return [shifted(position, velocity, h), shifted(velocity, system.acceleration(position, velocity), h)];
  }
}

// Kick, drift, kick: half a step of velocity, a whole step of position, the other half of
// velocity with the force at the new position. Symplectic when the force is conservative.
// With friction the second kick depends on the velocity it produces, so it is corrected once.
export class Leapfrog extends Integrator {
  override readonly name = "leapfrog";
  override readonly order = 2;
  override readonly evaluations = 2;

  protected override advance(system: System, position: Vector, velocity: Vector, h: number): [number[], number[]] {
    const half = shifted(velocity, system.acceleration(position, velocity), h / 2);
    const moved = shifted(position, half, h);
    let next = shifted(half, system.acceleration(moved, half), h / 2);
    if (!system.conservative) {
      next = shifted(half, system.acceleration(moved, next), h / 2);
    }
    return [moved, next];
  }
}

export class RungeKutta4 extends Integrator {
  override readonly name = "rk4";
  override readonly order = 4;
  override readonly evaluations = 4;

  protected override advance(system: System, position: Vector, velocity: Vector, h: number): [number[], number[]] {
    const a1 = system.acceleration(position, velocity);
    const v2 = shifted(velocity, a1, h / 2);
    const a2 = system.acceleration(shifted(position, velocity, h / 2), v2);
    const v3 = shifted(velocity, a2, h / 2);
    const a3 = system.acceleration(shifted(position, v2, h / 2), v3);
    const v4 = shifted(velocity, a3, h);
    const a4 = system.acceleration(shifted(position, v3, h), v4);
    const sixth = h / 6;
    return [
      position.map((value, i) => value + sixth * (velocity[i] + 2 * v2[i] + 2 * v3[i] + v4[i])),
      velocity.map((value, i) => value + sixth * (a1[i] + 2 * a2[i] + 2 * a3[i] + a4[i])),
    ];
  }
}
