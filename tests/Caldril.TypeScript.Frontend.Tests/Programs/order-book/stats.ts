import type { BookEvent } from "./orders.ts";

export interface EventSink {
  record(event: BookEvent): void;
}

// Prices and volume of the trades seen so far.
export class TradeStats implements EventSink {
  count = 0;
  volume = 0;
  turnover = 0;
  low = 0;
  high = 0;
  last = 0;

  record(event: BookEvent): void {
    if (event.kind !== "trade") {
      return;
    }
    const { price, quantity } = event.trade;
    this.low = this.count === 0 ? price : Math.min(this.low, price);
    this.high = Math.max(this.high, price);
    this.last = price;
    this.count += 1;
    this.volume += quantity;
    this.turnover += price * quantity;
  }

  // The volume-weighted average price, to a thousandth of a tick.
  get vwap(): string {
    return this.volume === 0 ? "none" : (this.turnover / this.volume).toFixed(3);
  }
}

export interface Account {
  readonly trader: string;
  // Units held (negative when short), cash in ticks, and quantity traded as maker and as taker.
  position: number;
  cash: number;
  made: number;
  taken: number;
}

// Every trader's position and cash, from the trades alone.
export class Ledger implements EventSink {
  private readonly accounts = new Map<string, Account>();

  private account(trader: string): Account {
    let account = this.accounts.get(trader);
    if (account === undefined) {
      account = { trader, position: 0, cash: 0, made: 0, taken: 0 };
      this.accounts.set(trader, account);
    }
    return account;
  }

  record(event: BookEvent): void {
    if (event.kind !== "trade") {
      return;
    }
    const trade = event.trade;
    const taker = this.account(trade.taker);
    const maker = this.account(trade.maker);
    const [buyer, seller] = trade.takerSide === "buy" ? [taker, maker] : [maker, taker];
    buyer.position += trade.quantity;
    buyer.cash -= trade.price * trade.quantity;
    seller.position -= trade.quantity;
    seller.cash += trade.price * trade.quantity;
    taker.taken += trade.quantity;
    maker.made += trade.quantity;
  }

  // The accounts in name order.
  get rows(): Account[] {
    return [...this.accounts.values()].sort((a, b) => (a.trader < b.trader ? -1 : a.trader > b.trader ? 1 : 0));
  }

  total(select: (account: Account) => number): number {
    return this.rows.reduce((sum, account) => sum + select(account), 0);
  }
}

// Follows order quantity from acceptance to its end.
export class Activity implements EventSink {
  accepted = 0;
  traded = 0;
  withdrawn = 0;
  amendedBy = 0;

  record(event: BookEvent): void {
    switch (event.kind) {
      case "accepted":
        this.accepted += event.request.quantity;
        break;
      case "trade":
        this.traded += event.trade.quantity;
        break;
      case "expired":
      case "cancelled":
        this.withdrawn += event.quantity;
        break;
      case "amended":
        this.amendedBy += event.change;
        break;
      case "rested":
      case "rejected":
        break;
      default: {
        const unreachable: never = event;
        return unreachable;
      }
    }
  }

  // What must still be open: a trade takes its quantity from two orders, the maker's and the taker's.
  get expectedOpen(): number {
    return this.accepted + this.amendedBy - 2 * this.traded - this.withdrawn;
  }
}
