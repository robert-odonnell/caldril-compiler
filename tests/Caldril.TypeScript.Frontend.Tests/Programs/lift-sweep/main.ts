interface Ride {
  name: string;
  from: number;
  to: number;
}

class Lift {
  floor = 0;
  private direction = 1;
  private waiting: Ride[] = [];
  private riding: Ride[] = [];

  request(ride: Ride): void {
    if (ride.from === ride.to) throw new Error("already on requested floor");
    this.waiting.push(ride);
  }

  get busy(): boolean {
    return this.waiting.length > 0 || this.riding.length > 0;
  }

  step(): string {
    const arrived = this.riding.filter(ride => ride.to === this.floor);
    this.riding = this.riding.filter(ride => ride.to !== this.floor);
    const waitingHere = this.waiting.filter(ride => ride.from === this.floor);
    const destinations = [
      ...this.riding.map(ride => ride.to),
      ...this.waiting.map(ride => ride.from),
      ...waitingHere.map(ride => ride.to),
    ];
    const ahead = destinations.some(stop => (stop - this.floor) * this.direction > 0);
    if (!ahead) this.direction *= -1;

    const boarding = waitingHere.filter(ride => (ride.to - ride.from) * this.direction > 0);
    this.riding.push(...boarding);
    this.waiting = this.waiting.filter(ride => !boarding.includes(ride));
    const current = this.floor;
    if (this.busy) this.floor += this.direction;

    const off = arrived.map(ride => ride.name).join(",");
    const on = boarding.map(ride => ride.name).join(",");
    return `${current}: off [${off}] on [${on}] next ${this.floor}`;
  }
}

interface Call {
  tick: number;
  ride: Ride;
}

const calls: Call[] = [
  { tick: 0, ride: { name: "Ada", from: 0, to: 5 } },
  { tick: 0, ride: { name: "Rae", from: 3, to: 1 } },
  { tick: 1, ride: { name: "Lin", from: 2, to: 4 } },
  { tick: 3, ride: { name: "Paz", from: 4, to: 0 } },
  { tick: 6, ride: { name: "Sol", from: 1, to: 3 } },
];

const lift = new Lift();
let tick = 0;
let nextCall = 0;
while (nextCall < calls.length || lift.busy) {
  while (nextCall < calls.length && calls[nextCall].tick === tick) {
    const { ride } = calls[nextCall];
    nextCall++;
    lift.request(ride);
    console.log(`call ${ride.name}: ${ride.from}->${ride.to}`);
  }
  if (lift.busy) {
    console.log(`tick ${tick}, floor ${lift.step()}`);
  }
  tick++;
}

console.log(`idle on floor ${lift.floor} after ${tick} ticks`);
try {
  lift.request({ name: "Mo", from: 2, to: 2 });
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
