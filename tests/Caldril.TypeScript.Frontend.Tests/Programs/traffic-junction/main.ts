// A four-way junction: two signal groups share one controller, cars queue on each
// approach, and a pedestrian button inserts an all-red crossing phase.

type Approach = "north" | "south" | "east" | "west";
type Colour = "red" | "red-amber" | "green" | "amber";
type PhaseName = "ns-go" | "ns-clear" | "ew-go" | "ew-clear" | "walk" | "all-red";

interface Phase {
  readonly name: PhaseName;
  readonly duration: number;
  readonly northSouth: Colour;
  readonly eastWest: Colour;
  readonly walk: boolean;
}

const PHASES: Record<PhaseName, Phase> = {
  "ns-go": { name: "ns-go", duration: 6, northSouth: "green", eastWest: "red", walk: false },
  "ns-clear": { name: "ns-clear", duration: 2, northSouth: "amber", eastWest: "red-amber", walk: false },
  "ew-go": { name: "ew-go", duration: 4, northSouth: "red", eastWest: "green", walk: false },
  "ew-clear": { name: "ew-clear", duration: 2, northSouth: "red-amber", eastWest: "amber", walk: false },
  walk: { name: "walk", duration: 3, northSouth: "red", eastWest: "red", walk: true },
  "all-red": { name: "all-red", duration: 1, northSouth: "red", eastWest: "red", walk: false },
};

const APPROACHES: readonly Approach[] = ["north", "south", "east", "west"];

interface Car {
  readonly id: number;
  readonly approach: Approach;
  readonly arrivedAt: number;
}

interface Arrival {
  readonly tick: number;
  readonly approach: Approach;
  readonly count: number;
}

class Controller {
  private phase: Phase = PHASES["ns-go"];
  private remaining = PHASES["ns-go"].duration;
  private walkRequested = false;
  private resumeWith: PhaseName = "ew-go";
  private greenExtension = 0;
  readonly history: PhaseName[] = ["ns-go"];
  walkPhases = 0;

  current(): Phase {
    return this.phase;
  }

  pressButton(): void {
    this.walkRequested = true;
  }

  // A long queue on the green approach may hold the green, at most twice in a row.
  extendIfBusy(queued: number): boolean {
    const green = this.phase.name === "ns-go" || this.phase.name === "ew-go";
    if (green && this.remaining === 1 && queued >= 4 && this.greenExtension < 2) {
      this.remaining += 2;
      this.greenExtension++;
      return true;
    }
    return false;
  }

  private enter(name: PhaseName): void {
    this.phase = PHASES[name];
    this.remaining = this.phase.duration;
    this.history.push(name);
  }

  tick(): void {
    this.remaining--;
    if (this.remaining > 0) {
      return;
    }
    this.greenExtension = 0;
    switch (this.phase.name) {
      case "ns-go":
        this.enter("ns-clear");
        break;
      case "ew-go":
        this.enter("ew-clear");
        break;
      case "ns-clear":
      case "ew-clear": {
        const next: PhaseName = this.phase.name === "ns-clear" ? "ew-go" : "ns-go";
        if (this.walkRequested) {
          this.resumeWith = next;
          this.enter("all-red");
        } else {
          this.enter(next);
        }
        break;
      }
      case "all-red":
        if (this.walkRequested) {
          this.walkRequested = false;
          this.walkPhases++;
          this.enter("walk");
        } else {
          this.enter(this.resumeWith);
        }
        break;
      case "walk":
        this.enter("all-red");
        break;
    }
  }
}

function colourFor(phase: Phase, approach: Approach): Colour {
  return approach === "north" || approach === "south" ? phase.northSouth : phase.eastWest;
}

function lamp(colour: Colour): string {
  switch (colour) {
    case "red":
      return "R--";
    case "red-amber":
      return "RA-";
    case "green":
      return "--G";
    case "amber":
      return "-A-";
  }
}

class Junction {
  private readonly queues = new Map<Approach, Car[]>();
  private readonly controller = new Controller();
  private readonly waits = new Map<Approach, number[]>();
  private readonly peaks = new Map<Approach, number>();
  private nextCar = 1;
  private extensions = 0;
  readonly lines: string[] = [];

  constructor() {
    for (const approach of APPROACHES) {
      this.queues.set(approach, []);
      this.waits.set(approach, []);
      this.peaks.set(approach, 0);
    }
  }

  private queue(approach: Approach): Car[] {
    const cars = this.queues.get(approach);
    if (cars === undefined) {
      throw new Error("no queue for " + approach);
    }
    return cars;
  }

  private admit(tick: number, arrivals: readonly Arrival[]): void {
    for (const arrival of arrivals) {
      if (arrival.tick !== tick) {
        continue;
      }
      const cars = this.queue(arrival.approach);
      for (let i = 0; i < arrival.count; i++) {
        cars.push({ id: this.nextCar++, approach: arrival.approach, arrivedAt: tick });
      }
      const peak = this.peaks.get(arrival.approach) ?? 0;
      if (cars.length > peak) {
        this.peaks.set(arrival.approach, cars.length);
      }
    }
  }

  private release(tick: number): string[] {
    const passed: string[] = [];
    const phase = this.controller.current();
    for (const approach of APPROACHES) {
      const cars = this.queue(approach);
      if (colourFor(phase, approach) === "green" && cars.length > 0) {
        const car = cars.shift();
        if (car !== undefined) {
          this.waits.get(approach)?.push(tick - car.arrivedAt);
          passed.push(approach.charAt(0).toUpperCase() + String(car.id));
        }
      }
    }
    return passed;
  }

  run(ticks: number, arrivals: readonly Arrival[], buttonPresses: readonly number[]): void {
    for (let tick = 0; tick < ticks; tick++) {
      this.admit(tick, arrivals);
      if (buttonPresses.includes(tick)) {
        this.controller.pressButton();
      }
      const phase = this.controller.current();
      const passed = this.release(tick);
      const greenQueue =
        phase.name === "ns-go"
          ? Math.max(this.queue("north").length, this.queue("south").length)
          : Math.max(this.queue("east").length, this.queue("west").length);
      const extended = this.controller.extendIfBusy(greenQueue);
      if (extended) {
        this.extensions++;
      }
      if (tick % 3 === 0 || extended || phase.walk) {
        const queues = APPROACHES.map((a) => String(this.queue(a).length)).join("/");
        this.lines.push(
          "t=" +
            String(tick).padStart(2, "0") +
            " " +
            phase.name.padEnd(8) +
            " NS " +
            lamp(phase.northSouth) +
            " EW " +
            lamp(phase.eastWest) +
            (phase.walk ? " WALK" : "     ") +
            " queues " +
            queues +
            (passed.length > 0 ? " passed " + passed.join(",") : "") +
            (extended ? " (green held)" : ""),
        );
      }
      this.controller.tick();
    }
  }

  summary(): string[] {
    const out: string[] = [];
    for (const approach of APPROACHES) {
      const waits = this.waits.get(approach) ?? [];
      const total = waits.reduce((sum, w) => sum + w, 0);
      const mean = waits.length === 0 ? "n/a" : (total / waits.length).toFixed(2);
      out.push(
        approach.padEnd(5) +
          " passed " +
          String(waits.length).padStart(2) +
          ", mean wait " +
          mean +
          ", peak queue " +
          String(this.peaks.get(approach) ?? 0) +
          ", left " +
          String(this.queue(approach).length),
      );
    }
    out.push("green extensions: " + String(this.extensions) + ", walk phases: " + String(this.controller.walkPhases));
    const counts = new Map<PhaseName, number>();
    for (const name of this.controller.history) {
      counts.set(name, (counts.get(name) ?? 0) + 1);
    }
    out.push(
      "phases entered: " +
        Array.from(counts.entries())
          .map(([name, count]) => name + " x" + String(count))
          .join(", "),
    );
    return out;
  }
}

const arrivals: Arrival[] = [
  { tick: 0, approach: "north", count: 3 },
  { tick: 0, approach: "east", count: 2 },
  { tick: 2, approach: "south", count: 9 },
  { tick: 5, approach: "west", count: 4 },
  { tick: 9, approach: "north", count: 6 },
  { tick: 14, approach: "east", count: 5 },
  { tick: 20, approach: "south", count: 2 },
  { tick: 26, approach: "west", count: 1 },
  { tick: 31, approach: "north", count: 2 },
];

const junction = new Junction();
junction.run(48, arrivals, [7, 30]);
for (const line of junction.lines) {
  console.log(line);
}
for (const line of junction.summary()) {
  console.log(line);
}

const idle = new Junction();
idle.run(30, [], []);
console.log("idle junction: " + String(idle.lines.length) + " log lines");
console.log(idle.summary().at(5));
