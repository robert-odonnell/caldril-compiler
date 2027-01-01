type Order =
  | { state: "basket"; items: number }
  | { state: "paid"; items: number; receipt: string }
  | { state: "sent"; parcel: string }
  | { state: "closed"; reason: string };

type Action =
  | { kind: "add"; count: number }
  | { kind: "pay"; receipt: string }
  | { kind: "dispatch"; parcel: string }
  | { kind: "deliver" }
  | { kind: "cancel" };

function update(order: Order, action: Action): Order {
  switch (order.state) {
    case "basket":
      if (action.kind === "add" && action.count > 0) {
        return { state: "basket", items: order.items + action.count };
      }
      if (action.kind === "pay" && order.items > 0) {
        return { state: "paid", items: order.items, receipt: action.receipt };
      }
      if (action.kind === "cancel") return { state: "closed", reason: "void" };
      break;
    case "paid":
      if (action.kind === "dispatch") {
        return { state: "sent", parcel: action.parcel };
      }
      if (action.kind === "cancel") {
        return { state: "closed", reason: `refund ${order.receipt}` };
      }
      break;
    case "sent":
      if (action.kind === "deliver") {
        return { state: "closed", reason: `received ${order.parcel}` };
      }
      break;
    case "closed":
      break;
  }
  return order;
}

function describe(order: Order): string {
  switch (order.state) {
    case "basket":
      return `basket ${order.items}`;
    case "paid":
      return `paid ${order.receipt} for ${order.items}`;
    case "sent":
      return `sent ${order.parcel}`;
    case "closed":
      return order.reason;
  }
}

function replay(name: string, actions: Action[]): void {
  let order: Order = { state: "basket", items: 0 };
  console.log(`order ${name}`);
  for (const action of actions) {
    const next = update(order, action);
    const result = next === order ? "ignored" : "accepted";
    console.log(`  ${action.kind} ${result}: ${describe(next)}`);
    order = next;
  }
}

replay("collection", [
  { kind: "pay", receipt: "R0" },
  { kind: "add", count: 2 },
  { kind: "pay", receipt: "R1" },
  { kind: "dispatch", parcel: "P1" },
  { kind: "cancel" },
  { kind: "deliver" },
  { kind: "deliver" },
]);

replay("return", [
  { kind: "add", count: 4 },
  { kind: "pay", receipt: "R2" },
  { kind: "cancel" },
  { kind: "dispatch", parcel: "P2" },
]);

replay("empty", [{ kind: "cancel" }]);
