import {
  Order,
  type OrderEvent,
  type OrderLine,
  type OrderState,
} from "./order.ts";
import { Signal } from "./signal.ts";

type Envelope = { seq: number; order: string; action: OrderEvent };
type Change = {
  order: string;
  before: OrderState;
  after: OrderState;
  seq: number;
  value: number;
};

class Orders {
  readonly changed = new Signal<Change>("orders");
  private orders = new Map<string, Order>();
  private seen = new Set<number>();
  register(name: string, lines: OrderLine[]): void {
    this.orders.set(name, new Order(name, lines));
  }
  consume(event: Envelope): void {
    if (this.seen.has(event.seq)) {
      console.log("replay " + event.seq);
      return;
    }
    const order = this.orders.get(event.order);
    if (order === undefined) throw new Error("unknown order " + event.order);
    const before = order.state;
    order.apply(event.action);
    this.seen.add(event.seq);
    this.changed.emit({
      order: order.id,
      before,
      after: order.state,
      seq: event.seq,
      value: order.total,
    });
  }
}

class FulfilmentBoard {
  private positions = new Map<OrderState, Set<string>>();
  private charged = new Map<string, number>();
  apply(c: Change): void {
    this.positions.get(c.before)?.delete(c.order);
    const now = this.positions.get(c.after) ?? new Set<string>();
    now.add(c.order);
    this.positions.set(c.after, now);
    if (c.after === "paid") this.charged.set(c.order, c.value);
    if (c.after === "refunded") this.charged.delete(c.order);
  }
  summary(): string {
    const states = [...this.positions]
      .filter(([, ids]) => ids.size > 0)
      .map(([state, ids]) => state + "=" + [...ids].join(","));
    return (
      states.join(" ") +
      " collected " +
      [...this.charged.values()].reduce((n, v) => n + v, 0)
    );
  }
}

const orders = new Orders();
const board = new FulfilmentBoard();

orders.changed.on((change) => board.apply(change), 10);
orders.changed.on((change) =>
  console.log(
    `event ${change.seq}: ${change.order} -> ${change.after} | ${board.summary()}`,
  ),
);
orders.register("wren", [{ item: "card", price: 200, quantity: 3 }]);
orders.register("tern", [{ item: "poster", price: 950, quantity: 1 }]);

const events: Envelope[] = [
  { seq: 1, order: "wren", action: { type: "place" } },
  { seq: 2, order: "tern", action: { type: "place" } },
  { seq: 3, order: "tern", action: { type: "pay", amount: 905 } },
  { seq: 4, order: "wren", action: { type: "pay", amount: 600 } },
  { seq: 3, order: "tern", action: { type: "pay", amount: 950 } },
  { seq: 4, order: "wren", action: { type: "pay", amount: 600 } },
  {
    seq: 5,
    order: "wren",
    action: { type: "ship", carrier: "post", tracking: "W1" },
  },
  {
    seq: 6,
    order: "tern",
    action: { type: "cancel", reason: "changed address" },
  },
  { seq: 7, order: "wren", action: { type: "deliver" } },
  { seq: 8, order: "wren", action: { type: "refund" } },
];

for (const event of events) {
  try {
    orders.consume(event);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log("rejected " + event.seq + " " + error.message);
  }
}

console.log(board.summary());
