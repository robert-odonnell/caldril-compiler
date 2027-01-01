import { List } from "./list.ts";
import { State } from "./systems.ts";
import type { System } from "./systems.ts";

// Every state an integration passed through, with the system's energy there. The
// samples sit in flat lists: a time, the coordinates and the energy for each one.
export class Trajectory {
  readonly system: System;
  readonly method: string;
  readonly step: number;
  private readonly times = new List<number>();
  private readonly positions = new List<number>();
  private readonly velocities = new List<number>();
  private readonly energies = new List<number>();
  private width = 0;

  constructor(system: System, method: string, step: number) {
    this.system = system;
    this.method = method;
    this.step = step;
  }

  record(state: State): void {
    this.width = state.position.length;
    this.times.add(state.time);
    for (let i = 0; i < this.width; i++) {
      this.positions.add(state.position[i]);
      this.velocities.add(state.velocity[i]);
    }
    this.energies.add(this.system.energy(state));
  }

  get samples(): number {
    return this.times.length();
  }

  time(sample: number): number {
    return this.times.get(sample);
  }

  position(sample: number, coordinate: number): number {
    return this.positions.get(sample * this.width + coordinate);
  }

  velocity(sample: number, coordinate: number): number {
    return this.velocities.get(sample * this.width + coordinate);
  }

  energy(sample: number): number {
    return this.energies.get(sample);
  }

  state(sample: number): State {
    const position: number[] = [];
    const velocity: number[] = [];
    for (let i = 0; i < this.width; i++) {
      position.push(this.position(sample, i));
      velocity.push(this.velocity(sample, i));
    }
    return new State(this.time(sample), position, velocity);
  }

  get last(): State {
    return this.state(this.samples - 1);
  }
}
