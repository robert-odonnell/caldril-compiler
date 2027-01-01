import type { Stop } from "./journeys.ts";

export interface Ride {
  name: string;
  from: number;
  to: number;
}

export class Lift {
  floor = 0;
  private direction = 1;
  private waiting: Ride[] = [];
  private riding: Ride[] = [];

  constructor(start: number) {
    this.floor = start;
  }
  get workload(): number {
    return this.riding.length + this.waiting.length;
  }
  get heading(): number {
    return this.direction;
  }
  request(ride: Ride): void {
    if (ride.from === ride.to) throw new Error("already on requested floor");
    this.waiting.push(ride);
  }

  get busy(): boolean {
    return this.waiting.length > 0 || this.riding.length > 0;
  }

  step(): Stop {
    const arrived = this.riding.filter((ride) => ride.to === this.floor);
    this.riding = this.riding.filter((ride) => ride.to !== this.floor);
    const waitingHere = this.waiting.filter((ride) => ride.from === this.floor);
    const destinations = [
      ...this.riding.map((ride) => ride.to),
      ...this.waiting.map((ride) => ride.from),
      ...waitingHere.map((ride) => ride.to),
    ];
    const ahead = destinations.some(
      (stop) => (stop - this.floor) * this.direction > 0,
    );
    if (!ahead) this.direction *= -1;

    const boarding = waitingHere.filter(
      (ride) => (ride.to - ride.from) * this.direction > 0,
    );
    this.riding.push(...boarding);
    this.waiting = this.waiting.filter((ride) => !boarding.includes(ride));
    const current = this.floor;
    if (this.busy) this.floor += this.direction;

    return {
      floor: current,
      off: arrived.map((r) => r.name),
      on: boarding.map((r) => r.name),
      next: this.floor,
    };
  }
}
