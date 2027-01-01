import { Repository } from "./events/aggregate.ts";
import { ConflictError, EventStore } from "./events/store.ts";
import { OrderError, orders, total, type Order, type OrderCommand, type OrderEvent } from "./order.ts";

const store = new EventStore<OrderEvent>();
const repository = new Repository(store, orders);

const revenue = new Map<string, number>();
const customers = new Map<string, string>();
const unsubscribe = store.subscribe(({ stream, event }) => {
  if (event.type === "opened") customers.set(stream, event.customer);
  else if (event.type === "placed") {
    const customer = customers.get(stream)!;
    revenue.set(customer, (revenue.get(customer) ?? 0) + event.total);
  }
});

const show = (order: Order): string => {
  switch (order.status) {
    case "none":
      return "no order";
    case "cancelled":
      return `cancelled order of ${order.customer}`;
    default: {
      const listed = order.lines.map(({ sku, quantity }) => `${quantity}x${sku}`).join(" ");
      const lines = listed !== "" ? listed : "empty";
      return `${order.status} order of ${order.customer}: ${lines} = ${total(order).toFixed(2)}`;
    }
  }
};

function run(id: string, command: OrderCommand, expected?: number): void {
  try {
    const { state, version } = repository.execute(id, command, expected);
    console.log(`${id}@${version} ${command.do}: ${show(state)}`);
  } catch (error) {
    if (error instanceof OrderError || error instanceof ConflictError) console.log(`${id} ${command.do} refused: ${error.message}`);
    else throw error;
  }
}

const pen = { sku: "pen", quantity: 3, price: 1.25 };
run("a", { do: "add", line: pen });
run("a", { do: "open", customer: "Ann" });
run("a", { do: "add", line: pen });
run("a", { do: "add", line: { sku: "book", quantity: 1, price: 20 } });
run("a", { do: "add", line: { ...pen, quantity: 1 } });
run("a", { do: "remove", sku: "ink" });
run("a", { do: "place", coupon: "SPRING" }, 2);
run("a", { do: "place", coupon: "SPRING" });
run("a", { do: "remove", sku: "pen" });
run("b", { do: "open", customer: "Bob" });
run("b", { do: "place" });
run("b", { do: "add", line: { ...pen, quantity: 0 } });
run("b", { do: "cancel", reason: "changed my mind" });
run("b", { do: "cancel" });
run("c", { do: "open", customer: "Ann" });
run("c", { do: "add", line: { sku: "desk", quantity: 1, price: 150 } });
unsubscribe();
run("c", { do: "place" });

console.log([...revenue].map(([who, sum]) => `${who}: ${sum}`).join(", "));
console.log(["a", "b", "c"].map(id => `${id}:${repository.hasSnapshot(id)}`).join(" "));
const kinds: Record<string, number> = {};
store.subscribe(({ event: { type } }) => { kinds[type] = (kinds[type] ?? 0) + 1; }, { replay: true });
console.log(Object.entries(kinds).map(([k, n]) => `${k}=${n}`).join(" "));
for (const { version, event } of store.read("order-b")) console.log(version, JSON.stringify(event));
console.log(show(new Repository(store, orders).load("a").state));
