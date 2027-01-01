export type Side = "buy" | "sell";

interface RequestBase {
  readonly trader: string;
  readonly side: Side;
  readonly quantity: number;
}

// A market order takes whatever the book offers; the others never trade through their limit price.
export interface MarketRequest extends RequestBase {
  readonly kind: "market";
}

// "limit" rests what it cannot trade, "ioc" drops it, and "fok" trades in full or not at all.
export interface PricedRequest extends RequestBase {
  readonly kind: "limit" | "ioc" | "fok";
  readonly price: number;
}

export type OrderRequest = MarketRequest | PricedRequest;

// An order resting in the book. Prices are whole ticks.
export interface Order {
  readonly id: number;
  readonly trader: string;
  readonly side: Side;
  price: number;
  remaining: number;
}

// The maker's order was resting; the taker's order arrived and traded at the maker's price.
export interface Trade {
  readonly id: number;
  readonly price: number;
  readonly quantity: number;
  readonly takerSide: Side;
  readonly taker: string;
  readonly maker: string;
  readonly takerOrder: number;
  readonly makerOrder: number;
}

export type RejectReason =
  | "bad-quantity" | "bad-price" | "unknown-order" | "not-owner"
  | "self-trade" | "fok-unfillable" | "no-liquidity" | "would-cross";

export class OrderRejected extends Error {
  readonly reason: RejectReason;
  readonly trader: string;
  readonly orderId: number;

  constructor(reason: RejectReason, trader: string, orderId: number, detail: string) {
    super(detail);
    this.name = "OrderRejected";
    this.reason = reason;
    this.trader = trader;
    this.orderId = orderId;
  }
}

export type BookEvent =
  | { readonly kind: "accepted"; readonly orderId: number; readonly request: OrderRequest }
  | { readonly kind: "trade"; readonly trade: Trade }
  | { readonly kind: "rested"; readonly orderId: number; readonly price: number; readonly quantity: number }
  | { readonly kind: "expired"; readonly orderId: number; readonly quantity: number }
  | { readonly kind: "cancelled"; readonly orderId: number; readonly quantity: number }
  // `change` is the change in the order's open quantity.
  | { readonly kind: "amended"; readonly orderId: number; readonly change: number; readonly keptPriority: boolean }
  | { readonly kind: "rejected"; readonly reason: RejectReason; readonly trader: string; readonly orderId: number };

export type Listener = (event: BookEvent) => void;

export function opposite(side: Side): Side {
  return side === "buy" ? "sell" : "buy";
}
