import { VectorClock } from "./clock.ts";
import { GCounter, LwwRegister, PNCounter, checkLaws } from "./crdt.ts";
import type { Crdt } from "./crdt.ts";
import { Network, NetworkError } from "./network.ts";
import { Cart, Replica } from "./replica.ts";
import { CrdtMap, OrSet } from "./sets.ts";

const network = new Network();
const a = new Replica("A");
const b = new Replica("B");
const c = new Replica("C");
const replicas: readonly Replica[] = [a, b, c];
for (const replica of replicas) {
  network.join(replica);
}

function showAll(): void {
  for (const replica of replicas) {
    console.log(`  ${replica.id} ${replica.clock.describe()} ${replica.state.describe()}`);
  }
}

// Sends and returns the message id; a send the scenario expects to arrive must not be lost.
function send(from: string, to: string): number {
  const id = network.send(from, to);
  if (id === undefined) {
    throw new Error(`unexpected partition between ${from} and ${to}`);
  }
  return id;
}

const relations = (): string =>
  `A-B ${a.clock.compare(b.clock)}, A-C ${a.clock.compare(c.clock)}, B-C ${b.clock.compare(c.clock)}, B-A ${b.clock.compare(a.clock)}`;

console.log("1. A fills the cart; its state reaches B at once, and C late");
a.addItem("apples", 3);
a.addItem("pears", 2);
a.addCoupon("VIP");
a.setNote("leave at door");
a.visit();
const early = send("A", "B");
const late = send("A", "C");
console.log(`  ${network.deliver(early)}`);
b.addItem("apples", 2);
b.addCoupon("SPRING");
b.visit();
const viaB = send("B", "C");
console.log(`  ${network.deliver(viaB, true)}`);
console.log(`  ${network.deliver(late)}`);
console.log(`  ${network.deliver(viaB)}`);
console.log(`  ${network.deliver(send("B", "A"))}`);
showAll();
console.log(`  clocks: ${relations()}`);

console.log("2. a partition separates A from B and C; each side keeps working");
network.isolate(["A"]);
a.removeItem("pears");
a.addItem("apples", -1);
a.removeCoupon("SPRING");
a.setNote("ring bell");
b.addCoupon("SPRING");
b.addItem("apples", 4);
b.visit();
b.setNote("call first");
c.addItem("pears", 1);
c.addItem("plums", 1);
c.removeCoupon("VIP");
c.visit();
const swallowed = [network.send("A", "B"), network.send("C", "A"), network.send("B", "A")].filter((id) => id === undefined);
console.log(`  sends across the partition lost: ${swallowed.length} (network counts ${network.lost})`);
console.log(`  ${network.deliver(send("B", "C"))}`);
console.log(`  ${network.deliver(send("C", "B"))}`);
showAll();
console.log(`  clocks: ${relations()}`);
const apart: readonly Cart[] = [a.state, b.state, c.state];
const apartClocks: readonly VectorClock[] = [a.clock, b.clock, c.clock];

console.log("3. the partition heals; everyone sends to everyone, delivered newest first, one twice");
network.heal();
const round: number[] = [];
for (const from of replicas) {
  for (const to of replicas) {
    if (from !== to) {
      round.push(send(from.id, to.id));
    }
  }
}
round.reverse();
const newest = round.at(0);
if (newest === undefined) throw new Error("Empty delivery round");
console.log(`  ${network.deliver(newest, true)}`);
for (const id of round) {
  console.log(`  ${network.deliver(id)}`);
}
showAll();
const converged = replicas.every((replica) => replica.state.equals(a.state) && replica.clock.equals(a.clock));
console.log(`  converged: ${converged}; clocks: ${relations()}; messages still queued: ${network.pending.length}`);
console.log(`  merged/ignored: ${replicas.map((replica) => `${replica.id} ${replica.merged}/${replica.ignored}`).join(", ")}`);
console.log(`  apples ${a.state.items.get("apples")?.describe() ?? "absent"}; pears ${a.state.items.get("pears")?.describe() ?? "absent"}`);
console.log(`  note ${a.state.note.describe()}; visits ${a.state.visits.describe()}`);

// The three states from the partition merge to the same cart in every order and grouping.
const ORDERS: readonly (readonly number[])[] = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
const merges = ORDERS.map((order) => order.reduce((cart, i) => {
  const state = apart.at(i);
  if (state === undefined) throw new Error("Invalid replica");
  return cart.merge(state);
}, new Cart()));
console.log(`4. six merge orders of the partitioned states agree with the replicas: ${merges.every((cart) => cart.equals(a.state))}`);

// The laws, tried on sample states of every type.
function laws<T extends Crdt<T>>(title: string, samples: readonly T[]): void {
  const report = checkLaws(samples);
  const verdict = report.failures === 0 ? "all hold" : `${report.failures} fail (${report.broken.join(", ")})`;
  console.log(`  ${title}: ${samples.length} samples, ${report.checks} checks, ${verdict}`);
}

// A number merged by an arbitrary rule: most rules do not make a CRDT, and the laws show which.
interface Ruled extends Crdt<Ruled> {
  readonly value: number;
}
function ruled(value: number, rule: (mine: number, theirs: number) => number): Ruled {
  return {
    value,
    merge: (other) => ruled(rule(value, other.value), rule),
    equals: (other) => value === other.value,
    describe: () => String(value),
  };
}
const ruledSamples = (rule: (mine: number, theirs: number) => number): Ruled[] => [1, 2, 4, 8].map((value) => ruled(value, rule));

console.log("5. merge laws");
const counter = new GCounter().increment("A", 2);
laws("vector clock", [new VectorClock(), ...apartClocks]);
laws("G-counter", [new GCounter(), counter, counter.increment("B"), counter.increment("A").increment("C", 5)]);
const stock = new PNCounter().add("A", 5);
laws("PN-counter", [new PNCounter(), stock, stock.add("B", -2), stock.add("A", -1).add("C", 3)]);
const title = new LwwRegister<string>("draft");
laws("LWW register", [title, title.set("first", 1, "A"), title.set("second", 1, "B"), title.set("third", 2, "A")]);
const tags = new OrSet().add("x", "A1").add("y", "A2");
laws("OR-set", [new OrSet(), tags, tags.remove("x"), tags.add("x", "B1"), tags.remove("y").add("z", "C1")]);
const shelf = new CrdtMap<PNCounter>().update("nuts", "A1", new PNCounter(), (n) => n.add("A", 2));
laws("map of PN-counters", [new CrdtMap<PNCounter>(), shelf, shelf.remove("nuts"), shelf.update("nuts", "B1", new PNCounter(), (n) => n.add("B", 1))]);
laws("cart", [new Cart(), ...apart]);
laws("maximum", ruledSamples((mine, theirs) => Math.max(mine, theirs)));
laws("sum", ruledSamples((mine, theirs) => mine + theirs));
laws("keep mine", ruledSamples((mine) => mine));
laws("average", ruledSamples((mine, theirs) => (mine + theirs) / 2));

console.log("6. errors");
for (const attempt of [() => network.deliver(early), () => network.send("A", "D"), () => network.deliver(99)]) {
  try {
    console.log(`  accepted: ${attempt() ?? "nothing"}`);
  } catch (error) {
    if (!(error instanceof NetworkError)) {
      throw error;
    }
    console.log(`  NetworkError (${error.what}): ${error.message}`);
  }
}
