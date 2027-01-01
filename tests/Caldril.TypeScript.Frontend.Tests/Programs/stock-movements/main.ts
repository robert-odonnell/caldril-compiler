import { Warehouse, type Movement } from "./stock.ts";

const store = new Warehouse();
const journal: [string, Movement][] = [
  ["ink", { kind: "receive", units: 15 }],
  ["ink", { kind: "reserve", units: 12 }],
  ["paper", { kind: "receive", units: 25 }],
  ["ink", { kind: "reserve", units: 5 }],
  ["ink", { kind: "release", units: 4 }],
  ["ink", { kind: "ship", units: 8 }],
  ["ink", { kind: "ship", units: 1 }],
  ["paper", { kind: "reserve", units: 20 }],
  ["paper", { kind: "release", units: 21 }],
  ["tape", { kind: "receive", units: -2 }],
  ["paper", { kind: "release", units: 5 }],
  ["paper", { kind: "ship", units: 15 }],
];

for (const [sku, movement] of journal) {
  const before = store.snapshot(sku);
  const outcome = store.post(sku, movement);
  const after = store.snapshot(sku);
  console.log(`${sku} ${movement.kind} ${movement.units}: ${outcome}`);
  console.log(`  hand ${before.onHand}->${after.onHand}, held ${before.reserved}->${after.reserved}`);
}

let available = 0;
for (const sku of ["ink", "paper", "tape"]) {
  const { onHand, reserved } = store.snapshot(sku);
  available += onHand - reserved;
  console.log(`${sku} available ${onHand - reserved}`);
}
console.log(`available units ${available}`);
