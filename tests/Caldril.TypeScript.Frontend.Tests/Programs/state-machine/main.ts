import { StateMachine, TransitionError } from "./machine.ts";
import { Order, type OrderEvent } from "./order.ts";

type Light = "red" | "green" | "yellow";
const nextLight: Record<Light, Light> = { red: "green", green: "yellow", yellow: "red" };
const durations: Record<Light, number> = { red: 30, green: 25, yellow: 5 };
let light: Light = "red";
let elapsed = 0;
const cycle: string[] = [];
for (let i = 0; i < 7; i++) {
  cycle.push(`${light}@${elapsed}`);
  elapsed += durations[light];
  light = nextLight[light];
}
console.log(`traffic light: ${cycle.join(" ")}`);

type DoorState = "closed" | "open" | "locked";
type DoorEvent = "open" | "close" | "lock" | "unlock";
let hasKey = false;
const door = new StateMachine<DoorState, DoorEvent>("closed", [
  { from: "closed", event: "open", to: "open" },
  { from: "open", event: "close", to: "closed" },
  { from: "closed", event: "lock", to: "locked", guard: () => hasKey },
  { from: "locked", event: "unlock", to: "closed", guard: () => hasKey },
]);
const changes: string[] = [];
door.onTransition((from, to, event) => changes.push(`${from}->${to} on ${event}`));

const attempts: DoorEvent[] = ["open", "lock", "close", "lock", "unlock", "open"];
for (const event of attempts) {
  if (event === "lock") {
    hasKey = changes.length >= 2;
  }
  try {
    door.send(event);
    console.log(`door ${event}: now ${door.state}, next ${door.available().join("/")}`);
  } catch (e) {
    if (e instanceof TransitionError) {
      console.log(`door ${event}: refused (${e.message})`);
    }
  }
}
console.log(`door path: ${door.path.join(" > ")}`);
console.log(`door changes: ${changes.join(", ")}`);
console.log(`can unlock: ${door.can("unlock")}, can open: ${door.can("open")}`);

function process(order: Order, events: OrderEvent[]): void {
  for (const event of events) {
    try {
      order.apply(event);
    } catch (e) {
      if (e instanceof Error) {
        order.history.push(`rejected: ${e.message}`);
      }
    }
  }
  console.log(`order ${order.id} (total ${order.total}) ended ${order.state}`);
  for (const entry of order.history) {
    console.log(`  ${entry}`);
  }
  if (order.shipment !== null) {
    console.log(`  shipped with ${order.shipment.carrier} as ${order.shipment.tracking}`);
  }
}

process(new Order("A-1", [{ item: "book", price: 12, quantity: 2 }, { item: "pen", price: 3, quantity: 1 }]), [
  { type: "place" },
  { type: "pay", amount: 20 },
  { type: "pay", amount: 27 },
  { type: "ship", carrier: "PostNL", tracking: "3S12345" },
  { type: "cancel", reason: "changed mind" },
  { type: "deliver" },
]);
process(new Order("B-2", [{ item: "lamp", price: 40, quantity: 1 }]), [
  { type: "place" },
  { type: "pay", amount: 40 },
  { type: "cancel", reason: "out of stock" },
  { type: "refund" },
]);
process(new Order("C-3", []), [{ type: "place" }, { type: "deliver" }]);
