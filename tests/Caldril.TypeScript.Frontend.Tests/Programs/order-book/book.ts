import { OrderRejected, opposite } from "./orders.ts";
import type { BookEvent, Listener, Order, OrderRequest, RejectReason, Side, Trade } from "./orders.ts";

// The orders at one price, oldest first.
class PriceLevel {
  readonly price: number;
  readonly orders: Order[] = [];

  constructor(price: number) {
    this.price = price;
  }

  get quantity(): number {
    return this.orders.reduce((sum, order) => sum + order.remaining, 0);
  }
}

// One side of the book: its price levels, best price first.
class BookSide {
  readonly side: Side;
  readonly levels: PriceLevel[] = [];

  constructor(side: Side) {
    this.side = side;
  }

  // Whether price `a` has priority over price `b`: higher bids and lower offers come first.
  private ahead(a: number, b: number): boolean {
    return this.side === "buy" ? a > b : a < b;
  }

  // Whether an incoming order limited to `limit` may trade with this side at `price`: a market order
  // at any price, another only at its limit or at a price this side ranks ahead of it.
  reachable(price: number, limit: number | undefined): boolean {
    return limit === undefined || price === limit || this.ahead(price, limit);
  }

  // Queues an order behind the others at its price, opening a level in its place if the price is new.
  add(order: Order): void {
    let at = 0;
    while (at < this.levels.length && this.ahead(this.levels[at].price, order.price)) {
      at += 1;
    }
    let level = this.levels.at(at);
    if (level === undefined || level.price !== order.price) {
      level = new PriceLevel(order.price);
      this.levels.splice(at, 0, level);
    }
    level.orders.push(order);
  }

  // Takes an order out, and its level too when that leaves it empty.
  remove(order: Order): void {
    const at = this.levels.findIndex((level) => level.price === order.price);
    if (at < 0) {
      return;
    }
    const queue = this.levels[at].orders;
    const place = queue.indexOf(order);
    if (place >= 0) {
      queue.splice(place, 1);
    }
    if (queue.length === 0) {
      this.levels.splice(at, 1);
    }
  }
}

export interface Quote {
  readonly price: number;
  readonly quantity: number;
  readonly orders: number;
}

export interface Receipt {
  readonly orderId: number;
  readonly traded: number;
  // What the trades left of the order: a limit order rests it in the book, any other drops it.
  readonly unfilled: number;
}

interface Fill {
  readonly maker: Order;
  readonly quantity: number;
}

function isCount(value: number): boolean {
  return Number.isInteger(value) && value > 0;
}

export class OrderBook {
  private readonly bids = new BookSide("buy");
  private readonly asks = new BookSide("sell");
  private readonly open = new Map<number, Order>();
  private readonly listeners: Listener[] = [];
  private readonly events: BookEvent[] = [];
  private nextOrderId = 1;
  private nextTradeId = 1;

  // Adds a listener for every later event and returns the function that removes it.
  subscribe(listener: Listener): () => void {
    this.listeners.push(listener);
    return () => {
      const index = this.listeners.indexOf(listener);
      if (index >= 0) {
        this.listeners.splice(index, 1);
      }
    };
  }

  get log(): ReadonlyArray<BookEvent> {
    return this.events;
  }

  private emit(event: BookEvent): void {
    this.events.push(event);
    for (const listener of [...this.listeners]) {
      listener(event);
    }
  }

  private reject(reason: RejectReason, trader: string, orderId: number, detail: string): never {
    this.emit({ kind: "rejected", reason, trader, orderId });
    throw new OrderRejected(reason, trader, orderId, detail);
  }

  private side(side: Side): BookSide {
    return side === "buy" ? this.bids : this.asks;
  }

  // The resting orders an incoming order would trade with, in priority order, and how much of each.
  private plan(makers: BookSide, limit: number | undefined, quantity: number): Fill[] {
    const fills: Fill[] = [];
    let needed = quantity;
    for (const level of makers.levels) {
      if (needed === 0 || !makers.reachable(level.price, limit)) {
        break;
      }
      for (const maker of level.orders) {
        if (needed > 0) {
          const take = Math.min(needed, maker.remaining);
          fills.push({ maker, quantity: take });
          needed -= take;
        }
      }
    }
    return fills;
  }

  submit(request: OrderRequest): Receipt {
    const orderId = this.nextOrderId++;
    const { trader, side, quantity } = request;
    if (!isCount(quantity)) {
      this.reject("bad-quantity", trader, orderId, `quantity ${quantity} is not a positive whole number`);
    }
    const limit = request.kind === "market" ? undefined : request.price;
    if (limit !== undefined && !isCount(limit)) {
      this.reject("bad-price", trader, orderId, `price ${limit} is not a positive whole number of ticks`);
    }
    const makers = this.side(opposite(side));
    const fills = this.plan(makers, limit, quantity);
    const fillable = fills.reduce((sum, fill) => sum + fill.quantity, 0);
    const own = fills.find((fill) => fill.maker.trader === trader);
    if (own !== undefined) {
      this.reject("self-trade", trader, orderId, `it would trade with ${trader}'s own order ${own.maker.id}`);
    }
    if (request.kind === "fok" && fillable < quantity) {
      this.reject("fok-unfillable", trader, orderId, `only ${fillable} of ${quantity} can trade at ${request.price}`);
    }
    if (request.kind === "market" && fillable === 0) {
      this.reject("no-liquidity", trader, orderId, `there is nothing to ${side} at any price`);
    }
    this.emit({ kind: "accepted", orderId, request });
    for (const { maker, quantity: take } of fills) {
      maker.remaining -= take;
      if (maker.remaining === 0) {
        makers.remove(maker);
        this.open.delete(maker.id);
      }
      const id = this.nextTradeId++;
      const parties = { takerSide: side, taker: trader, maker: maker.trader, takerOrder: orderId, makerOrder: maker.id };
      const trade: Trade = { id, price: maker.price, quantity: take, ...parties };
      this.emit({ kind: "trade", trade });
    }
    const left = quantity - fillable;
    if (left > 0 && request.kind === "limit") {
      const order: Order = { id: orderId, trader, side, price: request.price, remaining: left };
      this.side(side).add(order);
      this.open.set(orderId, order);
      this.emit({ kind: "rested", orderId, price: order.price, quantity: left });
    } else if (left > 0) {
      this.emit({ kind: "expired", orderId, quantity: left });
    }
    return { orderId, traded: fillable, unfilled: left };
  }

  private owned(trader: string, orderId: number): Order {
    const order = this.open.get(orderId);
    if (order === undefined) {
      return this.reject("unknown-order", trader, orderId, `there is no open order ${orderId}`);
    }
    if (order.trader !== trader) {
      return this.reject("not-owner", trader, orderId, `order ${orderId} belongs to ${order.trader}`);
    }
    return order;
  }

  // Withdraws an open order and returns the quantity that was still open.
  cancel(trader: string, orderId: number): number {
    const order = this.owned(trader, orderId);
    this.side(order.side).remove(order);
    this.open.delete(orderId);
    this.emit({ kind: "cancelled", orderId, quantity: order.remaining });
    return order.remaining;
  }

  // Changes an open order. Only a smaller quantity at the same price keeps its place in the queue;
  // a new price or a larger quantity sends the order to the back. Returns whether the place was kept.
  amend(trader: string, orderId: number, change: { price?: number; quantity?: number }): boolean {
    const order = this.owned(trader, orderId);
    const price = change.price ?? order.price;
    const quantity = change.quantity ?? order.remaining;
    if (!isCount(quantity)) {
      this.reject("bad-quantity", trader, orderId, `quantity ${quantity} is not a positive whole number`);
    }
    if (!isCount(price)) {
      this.reject("bad-price", trader, orderId, `price ${price} is not a positive whole number of ticks`);
    }
    const facing = this.side(opposite(order.side));
    const best = facing.levels.at(0);
    if (price !== order.price && best !== undefined && facing.reachable(best.price, price)) {
      this.reject("would-cross", trader, orderId, `a ${order.side} at ${price} would trade with the ${best.price} facing it`);
    }
    const delta = quantity - order.remaining;
    const keptPriority = price === order.price && delta <= 0;
    if (!keptPriority) {
      this.side(order.side).remove(order);
      order.price = price;
    }
    order.remaining = quantity;
    if (!keptPriority) {
      this.side(order.side).add(order);
    }
    this.emit({ kind: "amended", orderId, change: delta, keptPriority });
    return keptPriority;
  }

  // The best `count` price levels of a side.
  depth(side: Side, count: number): Quote[] {
    const levels = this.side(side).levels.slice(0, count);
    return levels.map((level) => ({ price: level.price, quantity: level.quantity, orders: level.orders.length }));
  }

  // The ids of the orders queued at an open order's price, first in line first.
  queueOf(orderId: number): number[] {
    const order = this.open.get(orderId);
    if (order === undefined) {
      return [];
    }
    const level = this.side(order.side).levels.find((candidate) => candidate.price === order.price);
    return level === undefined ? [] : level.orders.map((queued) => queued.id);
  }

  get openQuantity(): number {
    return [...this.open.values()].reduce((sum, order) => sum + order.remaining, 0);
  }
}
