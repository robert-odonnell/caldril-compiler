export type OrderState =
  | "cart"
  | "placed"
  | "paid"
  | "shipped"
  | "delivered"
  | "cancelled"
  | "refunded";

export type OrderEvent =
  | { type: "place" }
  | { type: "pay"; amount: number }
  | { type: "ship"; carrier: string; tracking: string }
  | { type: "deliver" }
  | { type: "cancel"; reason: string }
  | { type: "refund" };

export interface OrderLine {
  item: string;
  price: number;
  quantity: number;
}

export class Order {
  state: OrderState = "cart";
  paid = 0;
  shipment: { carrier: string; tracking: string } | null = null;
  readonly history: string[] = [];

  readonly id: string;
  readonly lines: OrderLine[];

  constructor(id: string, lines: OrderLine[]) {
    this.id = id;
    this.lines = lines;
  }

  get total(): number {
    return this.lines.reduce(
      (sum, line) => sum + line.price * line.quantity,
      0,
    );
  }

  apply(event: OrderEvent): void {
    const next = this.nextState(event);
    this.history.push(`${this.state} --${event.type}--> ${next}`);
    this.state = next;
  }

  private nextState(event: OrderEvent): OrderState {
    switch (event.type) {
      case "place":
        if (this.state === "cart" && this.lines.length > 0) {
          return "placed";
        }
        break;
      case "pay":
        if (this.state === "placed") {
          if (event.amount !== this.total) {
            throw new Error(
              `payment of ${event.amount} does not match total ${this.total}`,
            );
          }
          this.paid = event.amount;
          return "paid";
        }
        break;
      case "ship":
        if (this.state === "paid") {
          this.shipment = { carrier: event.carrier, tracking: event.tracking };
          return "shipped";
        }
        break;
      case "deliver":
        if (this.state === "shipped") {
          return "delivered";
        }
        break;
      case "cancel":
        if (this.state === "placed" || this.state === "paid") {
          this.history.push(`cancelled because ${event.reason}`);
          return this.paid > 0 ? "refunded" : "cancelled";
        }
        break;
      case "refund":
        if (this.state === "delivered") {
          return "refunded";
        }
        break;
    }
    throw new Error(
      `order ${this.id}: '${event.type}' is not allowed when ${this.state}`,
    );
  }
}
