import { Computed, Effect, Signal } from "./cells.ts";
import { money, OrderForm } from "./form.ts";
import { CycleError, Runtime } from "./runtime.ts";

// One tracking context for the whole program, handed to every cell.
const runtime = new Runtime();

/** The nodes that ran since the last call, with a count for any that ran more than once. */
function ran(): string {
  const runs = runtime.takeRuns();
  if (runs.size === 0) {
    return "nothing";
  }
  const names = [...runs.keys()].sort();
  return names.map((name) => ((runs.get(name) ?? 0) === 1 ? name : `${name} x${runs.get(name) ?? 0}`)).join(" ");
}

console.log("-- a diamond recomputes once per change");
const base = new Signal(runtime, "base", 1);
const double = new Computed(runtime, "double", () => base.get() * 2);
const next = new Computed(runtime, "next", () => base.get() + 1);
const sum = new Computed(runtime, "sum", () => double.get() + next.get());
console.log(`before anything is read: ran ${ran()}`);
const sums: number[] = [];
const watcher = new Effect(runtime, "watcher", () => {
  sums.push(sum.get());
});
console.log(`first run: sum ${sum.get()}; ran ${ran()}`);
base.set(2);
console.log(`base = 2: watcher saw ${sums.join(", ")}; ran ${ran()}`);
base.set(2);
console.log(`base = 2 again: ran ${ran()}`);
base.update((value) => value * 5);
console.log(`base = 10: watcher saw ${sums.join(", ")}, each 3 * base + 1; ran ${ran()}`);

console.log("-- batching");
const width = new Signal(runtime, "width", 2);
const height = new Signal(runtime, "height", 3);
const area = new Computed(runtime, "area", () => width.get() * height.get());
const areas: number[] = [];
const painter = new Effect(runtime, "painter", () => {
  areas.push(area.get());
});
width.set(4);
height.set(5);
console.log(`first paint, then two separate sets: painter saw ${areas.join(", ")}; ran ${ran()}`);
runtime.batch(() => {
  width.set(10);
  height.set(10);
  runtime.batch(() => width.set(7));
});
console.log(`three sets in a batch: painter saw ${areas.join(", ")}; ran ${ran()}`);
runtime.batch(() => {
  width.set(70);
  height.set(1);
});
console.log(`a batch that keeps the area at 70: painter saw ${areas.join(", ")}; ran ${ran()}`);

console.log("-- dynamic dependencies");
const useNick = new Signal(runtime, "useNick", false);
const fullName = new Signal(runtime, "fullName", "Ada Lovelace");
const nick = new Signal(runtime, "nick", "ada");
const label = new Computed(runtime, "label", () => (useNick.get() ? nick.get() : fullName.get()));
const labels: string[] = [];
const badge = new Effect(runtime, "badge", () => {
  labels.push(label.get());
});
console.log(`label reads [${label.sources.join(", ")}]; ran ${ran()}`);
nick.set("countess");
console.log(`nick changed while unused: ran ${ran()}`);
useNick.set(true);
console.log(`label reads [${label.sources.join(", ")}]; ran ${ran()}`);
fullName.set("A. A. Lovelace");
console.log(`full name changed while unused: ran ${ran()}; badge saw ${labels.join(" | ")}`);

console.log("-- equality functions");
interface Point {
  readonly x: number;
  readonly y: number;
}
const byValue = new Signal<Point>(runtime, "byValue", { x: 1, y: 2 }, (p, q) => p.x === q.x && p.y === q.y);
const byIdentity = new Signal<Point>(runtime, "byIdentity", { x: 1, y: 2 });
const side = new Computed(runtime, "side", () => (byValue.get().x >= 0 ? "east" : "west"));
const compass = new Effect(runtime, "compass", () => {
  labels.push(side.get());
});
const follower = new Effect(runtime, "follower", () => {
  labels.push(`${byIdentity.get().x},${byIdentity.get().y}`);
});
ran();
byValue.set({ x: 1, y: 2 });
console.log(`an equal point, compared by value: ran ${ran()}`);
byIdentity.set({ x: 1, y: 2 });
console.log(`an equal point, compared by identity: ran ${ran()}`);
byValue.set({ x: 8, y: 2 });
console.log(`a move that stays east: ran ${ran()} (compass reads ${compass.sources.join(", ")})`);
byValue.set({ x: -3, y: 2 });
console.log(`a move to the west: ran ${ran()}`);

console.log("-- cycles");
const loop = new Signal(runtime, "loop", false);
const sheet = new Map<string, Computed<number>>();
const cell = (name: string): number => sheet.get(name)?.get() ?? 0;
sheet.set("x", new Computed(runtime, "x", () => (loop.get() ? cell("y") + 1 : 5)));
sheet.set("y", new Computed(runtime, "y", () => cell("x") * 2));
sheet.set("z", new Computed(runtime, "z", () => cell("y") + 100));
console.log(`z = ${cell("z")}; ran ${ran()}`);
loop.set(true);
for (const name of ["z", "x"]) {
  try {
    console.log(`${name} = ${cell(name)}`);
  } catch (error) {
    if (!(error instanceof CycleError)) {
      throw error;
    }
    console.log(`reading ${name}: ${error.name}: ${error.message} (${error.path.length - 1} cells); ran ${ran()}`);
  }
}
loop.set(false);
console.log(`loop opened again: z = ${cell("z")}; ran ${ran()}`);

console.log("-- order form");
const coupons = new Map<string, number>([["SAVE10", 10], ["VIP20", 20]]);
const taxRates = new Map<string, number>([["NL", 21], ["DE", 19], ["US", 0]]);
const form = new OrderForm(runtime, coupons, taxRates);
const rendered: string[] = [];
const render = new Effect(runtime, "render", () => {
  rendered.push(form.summary.get());
});
let steps = 0;
let mostRuns = 0;

function step(title: string, change: () => void): void {
  change();
  const runs = runtime.takeRuns();
  const names = [...OrderForm.NODES, "render"];
  const busy = names.filter((name) => runs.has(name));
  const idle = names.filter((name) => !runs.has(name));
  steps++;
  for (const count of runs.values()) {
    mostRuns = Math.max(mostRuns, count);
  }
  console.log(`${title}: ${runs.has("render") ? (rendered.at(-1) ?? "") : "not rendered again"}`);
  if (busy.length === 0 || idle.length === 0) {
    console.log(`  ran: ${busy.length === 0 ? "nothing" : `all ${busy.length} nodes`}`);
  } else {
    console.log(`  ran: ${busy.join(" ")} | idle: ${idle.join(" ")}`);
  }
}

step("2 x 12.50 to NL", () => {});
step("quantity 3", () => form.quantity.set(3));
step("coupon SAVE10", () => form.coupon.set("SAVE10"));
step("coupon retyped as ' save10 '", () => form.coupon.set(" save10 "));
step("country US", () => form.country.set("US"));
step("express", () => form.express.set(true));
step("quantity 12", () => form.quantity.set(12));
step("DE, standard, VIP20 in one batch", () =>
  runtime.batch(() => {
    form.country.set("DE");
    form.express.set(false);
    form.coupon.set("VIP20");
  }),
);
step("quantity 0", () => form.quantity.set(0));
step("unit price 13.00 while invalid", () => form.unitCents.set(1300));
step("quantity 4", () => form.quantity.update((quantity) => quantity + 4));
step("render disposed, quantity 5", () => {
  render.dispose();
  form.quantity.set(5);
});
console.log(`total read on demand: ${money(form.total.get())}; ran ${ran()}`);
console.log(`${rendered.length} renders in ${steps} steps; most runs of one node in a step: ${mostRuns}`);
for (const effect of [watcher, painter, badge, compass, follower]) {
  effect.dispose();
}
base.set(99);
width.set(99);
console.log(`after disposing every effect: ran ${ran()}; render disposed ${render.isDisposed}`);
