import { Exposure } from "./exposure.ts";
import { Signal } from "./signal.ts";
import { Ring } from "./ring.ts";

type Severity = "warm" | "cold" | "normal";
type Reading = { minute: number; tenth: number };
type Notice = { probe: string; minute: number; state: Severity; mean: number };

class Probe {
  private readings = new Ring<Reading>(3);
  private state: Severity = "normal";
  private last = -1;
  readonly id: string;
  private low: number;
  private high: number;

  constructor(id: string, low: number, high: number) {
    this.id = id;
    this.low = low;
    this.high = high;
  }
  readonly notices = new Signal<Notice>("excursion");
  sample(reading: Reading): string {
    if (reading.minute <= this.last) throw new Error("out-of-order sample");
    if (this.last >= 0 && reading.minute - this.last > 5) {
      this.readings.clear();
    }
    this.last = reading.minute;
    this.readings.push(reading);
    const window = this.readings.recent();
    const mean = Math.round(
      window.reduce((sum, x) => sum + x.tenth, 0) / window.length,
    );
    if (window.length === this.readings.capacity) {
      const state =
        mean < this.low ? "cold" : mean > this.high ? "warm" : "normal";
      if (state !== this.state) {
        this.state = state;
        this.notices.emit({ probe: this.id, minute: this.last, state, mean });
      }
    }
    return `${this.id}@${this.last} [${window.map((r) => r.tenth).join(",")}] ${mean} ${this.state}`;
  }
}

class Excursions {
  private open = new Map<string, Notice>();
  private periods: string[] = [];
  observe(event: Notice): void {
    const last = this.open.get(event.probe);
    if (last !== undefined) {
      this.periods.push(
        `${event.probe} ${last.state} from ${last.minute} for ${event.minute - last.minute} minutes`,
      );
      this.open.delete(event.probe);
    }
    if (event.state !== "normal") this.open.set(event.probe, event);
  }
  report(): string[] {
    return [
      ...this.periods,
      ...[...this.open.values()].map(
        (event) => `${event.probe} still ${event.state} since ${event.minute}`,
      ),
    ];
  }
}

const cabinet = new Probe("cabinet", 20, 60),
  cart = new Probe("cart", 15, 55);
const history = new Excursions();

for (const p of [cabinet, cart]) {
  p.notices.on((event) => history.observe(event));
  p.notices.once((e) =>
    console.log("first excursion " + e.probe + " " + e.mean),
  );
}

const walks: readonly [number, number, number][] = [
  [0, 40, 35],
  [1, 60, 10],
  [2, 90, -5],
  [3, 85, 0],
  [4, 50, 55],
  [5, 35, 60],
  [6, 40, 65],
  [14, 15, 40],
  [15, 5, 40],
  [16, 5, 39],
  [17, 40, 42],
  [18, 45, 43],
];
const cabinetExposure = new Exposure(20, 60),
  cartExposure = new Exposure(15, 55);

for (const [minute, a, b] of walks) {
  cabinetExposure.observe(minute, a);
  cartExposure.observe(minute, b);
  console.log(cabinet.sample({ minute, tenth: a }));
  console.log(cart.sample({ minute, tenth: b }));
}
for (const line of history.report()) console.log(line);

cabinetExposure.report(cabinet.id);
cartExposure.report(cart.id);
