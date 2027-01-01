import type { Decider } from "./events/aggregate.ts";

export interface Line {
  readonly sku: string;
  readonly quantity: number;
  readonly price: number;
}

export type OrderEvent =
  | { readonly type: "opened"; readonly customer: string }
  | { readonly type: "lineAdded"; readonly line: Line }
  | { readonly type: "lineRemoved"; readonly sku: string }
  | { readonly type: "discounted"; readonly percent: number }
  | { readonly type: "placed"; readonly total: number }
  | { readonly type: "cancelled"; readonly reason?: string };

export type OrderCommand =
  | { do: "open"; customer: string }
  | { do: "add"; line: Line }
  | { do: "remove"; sku: string }
  | { do: "place"; coupon?: string }
  | { do: "cancel"; reason?: string };

export type Order =
  | { readonly status: "none" }
  | { readonly status: "open" | "placed"; readonly customer: string; readonly lines: readonly Line[]; readonly discount: number }
  | { readonly status: "cancelled"; readonly customer: string };

export class OrderError extends Error {}

const coupons = new Map([["SPRING", 10], ["VIP", 25]]);

export const total = ({ lines, discount }: { readonly lines: readonly Line[]; readonly discount: number }): number =>
  Math.round(lines.reduce((sum, { quantity, price }) => sum + quantity * price, 0) * (100 - discount)) / 100;

function active(order: Order) {
  if (order.status === "none") throw new OrderError("The order does not exist");
  if (order.status !== "open") throw new OrderError(`The order is ${order.status}`);
  return order;
}

export const orders: Decider<Order, OrderCommand, OrderEvent> = {
  name: "order",
  initial: { status: "none" },
  evolve(order, event) {
    switch (event.type) {
      case "opened": return { status: "open", customer: event.customer, lines: [], discount: 0 };
      case "lineAdded": {
        if (order.status !== "open") return order;
        const line = event.line;
        const known = order.lines.find(l => l.sku === line.sku);
        const lines = known
          ? order.lines.map(l => (l === known ? { ...l, quantity: l.quantity + line.quantity } : l))
          : [...order.lines, line];
        return { ...order, lines };
      }
      case "lineRemoved":
        return order.status === "open" ? { ...order, lines: order.lines.filter(l => l.sku !== event.sku) } : order;
      case "discounted": return order.status === "open" ? { ...order, discount: event.percent } : order;
      case "placed": return order.status === "open" ? { ...order, status: "placed" } : order;
      case "cancelled": return order.status === "none" ? order : { status: "cancelled", customer: order.customer };
    }
  },
  decide(order, command) {
    switch (command.do) {
      case "open":
        if (order.status !== "none") throw new OrderError("The order exists");
        return { type: "opened", customer: command.customer };
      case "add":
        active(order);
        if (command.line.quantity <= 0) throw new OrderError("A line needs a quantity");
        return { type: "lineAdded", line: command.line };
      case "remove":
        if (!active(order).lines.some(l => l.sku === command.sku)) return [];
        return { type: "lineRemoved", sku: command.sku };
      case "place": {
        const open = active(order);
        if (!open.lines.length) throw new OrderError("The order is empty");
        const percent = coupons.get(command.coupon ?? "") ?? open.discount;
        const events: OrderEvent[] = percent !== 0 ? [{ type: "discounted", percent }] : [];
        return [...events, { type: "placed", total: total({ ...open, discount: percent }) }];
      }
      case "cancel":
        if (order.status === "none" || order.status === "cancelled") throw new OrderError("Nothing to cancel");
        return { type: "cancelled", ...((command.reason ?? "") !== "" && { reason: command.reason }) };
    }
  },
};
