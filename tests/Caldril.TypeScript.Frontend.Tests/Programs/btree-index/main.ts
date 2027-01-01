import { BTree, BTreeError } from "./btree.ts";
import { compareNumbers, compareSlots, numberKeys, showSlot, slotKeys, wordKeys } from "./keys.ts";
import type { KeySpace, Keyed, SlotKey } from "./keys.ts";
import { bulkLoad, runScenario } from "./scenario.ts";
import type { ScenarioPlan } from "./scenario.ts";

const showNumber = (n: number): string => String(n);

console.log("-- shape at minimum degree 2 (one to three keys in a node)");
const small = new BTree<number, string>(2, compareNumbers);
const arrivals = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 25, 35, 45, 55];
arrivals.forEach((n, index) => {
  small.set(n, `v${n}`);
  if (index === 2 || index === 3 || index === 9 || index === arrivals.length - 1) {
    console.log(`after ${String(index + 1).padStart(2)} keys: ${small.describe(showNumber)}`);
  }
});
for (const n of [25, 60, 40, 10, 20, 100]) {
  const gone = small.delete(n);
  const height = small.validate(showNumber).height;
  console.log(`delete ${String(n).padStart(3)} ${gone ? "ok" : "no"}: ${small.describe(showNumber)} height ${height}`);
}
console.log(`delete 99 ${small.delete(99) ? "ok" : "no"}; size ${small.size}; splits ${small.splits}, merges ${small.merges}, borrows ${small.borrows}`);

console.log("-- generated scenarios against a sorted-array model");
function report<K>(space: KeySpace<K>, plan: ScenarioPlan): void {
  const r = runScenario(space, plan);
  const c = r.counts;
  const s = r.stats;
  console.log(
    `${space.name.padEnd(6)} t=${plan.degree}: +${c.added} ~${c.updated} -${c.removed} (${c.absent} absent), ` +
      `${c.hits}/${c.lookups} lookups hit, ${c.scans} scans over ${c.scanned} keys, ${c.checks} checks`,
  );
  console.log(
    `  size ${s.keys} height ${s.height} nodes ${s.nodes} fill ${s.minFill}..${s.maxFill}; ` +
      `splits ${r.splits} merges ${r.merges} borrows ${r.borrows}; digest ${r.digest}; drained to empty`,
  );
}
report(numberKeys(), { degree: 2, seed: 11, steps: 400, keyRange: 160 });
report(numberKeys(), { degree: 3, seed: 11, steps: 400, keyRange: 160 });
report(numberKeys(), { degree: 4, seed: 12, steps: 400, keyRange: 160 });
report(numberKeys(), { degree: 8, seed: 13, steps: 500, keyRange: 300 });
report(wordKeys(), { degree: 2, seed: 21, steps: 400, keyRange: 200 });
report(wordKeys(), { degree: 5, seed: 22, steps: 400, keyRange: 512 });
report(slotKeys(), { degree: 3, seed: 31, steps: 400, keyRange: 180 });

console.log("-- a stock index over composite slot keys");
interface StockRow extends Keyed<SlotKey> {
  readonly item: string;
  readonly quantity: number;
}
function slot(aisle: string, shelf: number, bin: number): SlotKey {
  return { aisle, shelf, bin };
}
const rows: StockRow[] = [
  { key: slot("C", 1, 4), item: "hinge", quantity: 240 },
  { key: slot("A", 2, 11), item: "bracket", quantity: 75 },
  { key: slot("B", 0, 3), item: "washer", quantity: 1200 },
  { key: slot("B", 4, 1), item: "anchor", quantity: 310 },
  { key: slot("A", 0, 2), item: "bolt M6", quantity: 800 },
  { key: slot("B", 2, 10), item: "rivet", quantity: 950 },
  { key: slot("B", 2, 2), item: "nut M6", quantity: 640 },
  { key: slot("C", 0, 7), item: "latch", quantity: 58 },
  { key: slot("B", 0, 3), item: "washer, zinc", quantity: 1150 },
  { key: slot("E", 1, 1), item: "handle", quantity: 44 },
  { key: slot("B", 3, 6), item: "screw 4x30", quantity: 2000 },
];
const stock = new BTree<SlotKey, StockRow>(2, compareSlots);
const replaced = bulkLoad(stock, rows);
const loaded = stock.validate(showSlot);
console.log(`loaded ${rows.length} rows: ${stock.size} slots, ${replaced} replaced, height ${loaded.height}, ${loaded.nodes} nodes`);
const order: string[] = [];
let pieces = 0;
stock.forEach((key, row) => {
  order.push(showSlot(key));
  pieces += row.quantity;
});
console.log(`in order: ${order.join(" ")}; ${pieces} pieces`);
const aisleB: string[] = [];
const inAisleB = stock.range(slot("B", 0, 0), slot("C", 0, 0), (key, row) => aisleB.push(`${showSlot(key)} ${row.item}`));
console.log(`aisle B (${inAisleB}): ${aisleB.join(", ")}`);
for (const from of [slot("B", 1, 0), slot("C", 0, 7), slot("E", 1, 2)]) {
  const next = stock.ceiling(from);
  console.log(`first slot at or after ${showSlot(from)}: ${next === undefined ? "none" : `${showSlot(next.key)} ${next.value.item}`}`);
}

console.log("-- refused trees and broken invariants");
function attempt(title: string, action: () => string): void {
  try {
    console.log(`${title}: ${action()}`);
  } catch (error) {
    if (!(error instanceof BTreeError)) throw error;
    console.log(`${title}: ${error.name} [${error.rule}] ${error.message}`);
  }
}
attempt("degree 1", () => `built a tree of degree ${new BTree<number, number>(1, compareNumbers).degree}`);

interface Ticket {
  priority: number;
  readonly label: string;
}
const tickets: Ticket[] = [1, 2, 3, 4, 5, 6, 7, 8, 9].map((priority) => ({ priority, label: `T${priority}` }));
const queue = new BTree<Ticket, string>(2, (a, b) => a.priority - b.priority);
for (const ticket of tickets) queue.set(ticket, ticket.label);
const showTicket = (ticket: Ticket): string => `${ticket.label}@${ticket.priority}`;
attempt("tickets as stored", () => `valid, ${queue.validate(showTicket).keys} keys in ${queue.describe(showTicket)}`);
tickets[2].priority = 50;
attempt("after T3 is changed in place", () => `valid, ${queue.validate(showTicket).keys} keys`);
