import { OrderBook, type Quote } from "./book.ts";
import { OrderRejected, type Side, type Trade } from "./orders.ts";
import { SESSION, ScriptError, parseStep, stepsOf, type Action } from "./script.ts";
import { type Account, Activity, type EventSink, Ledger, TradeStats } from "./stats.ts";

const book = new OrderBook();
const stats = new TradeStats();
const ledger = new Ledger();
const activity = new Activity();
const sinks: EventSink[] = [stats, ledger, activity];
for (const sink of sinks) {
  book.subscribe((event) => sink.record(event));
}

// The trades since the last view of the book, gathered by a listener that is removed at the end.
let recent: Trade[] = [];
const stopGathering = book.subscribe((event) => {
  if (event.kind === "trade") {
    recent.push(event.trade);
  }
});

const tags = new Map<string, number>();
let orders = 0;

function resolve(ref: string): number {
  return ref.startsWith("#") ? (tags.get(ref) ?? 0) : Number(ref);
}

function tradeText(trade: Trade): string {
  const [verb, link] = trade.takerSide === "buy" ? ["buys", "from"] : ["sells", "to"];
  return `t${trade.id} ${trade.taker} ${verb} ${trade.quantity}@${trade.price} ${link} ${trade.maker}`;
}

function levels(side: Side): string {
  const quotes = book.depth(side, 5);
  return quotes.length === 0 ? "(empty)" : quotes.map((quote) => `${quote.price} x ${quote.quantity} (${quote.orders})`).join(" | ");
}

function quoteText(quote: Quote | undefined): string {
  return quote === undefined ? "none" : `${quote.quantity} at ${quote.price}`;
}

function view(title: string): void {
  console.log(`-- ${title}: ${orders} orders so far, ${recent.length} trades since the last view (taker named first)`);
  for (let start = 0; start < recent.length; start += 3) {
    console.log(`   ${recent.slice(start, start + 3).map(tradeText).join("; ")}`);
  }
  recent = [];
  const bid = book.depth("buy", 1).at(0);
  const offer = book.depth("sell", 1).at(0);
  const spread = bid !== undefined && offer !== undefined ? `, spread ${offer.price - bid.price}` : "";
  console.log(`   offers ${levels("sell")}`);
  console.log(`   bids   ${levels("buy")}`);
  const prices = stats.count === 0 ? "no trades" : `VWAP ${stats.vwap} over ${stats.volume}, last ${stats.last}`;
  console.log(`   best bid ${quoteText(bid)}, best offer ${quoteText(offer)}${spread}; ${prices}`);
}

// Carries out one step and returns a note worth printing, or an empty string.
function perform(action: Action): string {
  switch (action.op) {
    case "order": {
      orders += 1;
      const receipt = book.submit(action.request);
      if (action.tag !== "") {
        tags.set(action.tag, receipt.orderId);
      }
      if (action.request.kind === "limit" || receipt.unfilled === 0) {
        return "";
      }
      return `order ${receipt.orderId} traded ${receipt.traded} and dropped ${receipt.unfilled}`;
    }
    case "cancel":
      book.cancel(action.trader, resolve(action.ref));
      return "";
    case "amend": {
      const id = resolve(action.ref);
      const { trader, value } = action;
      const kept = action.field === "qty" ? book.amend(trader, id, { quantity: value }) : book.amend(trader, id, { price: value });
      return `order ${id} ${kept ? "keeps its place" : "goes to the back"}; the queue at its price is ${book.queueOf(id).join(", ")}`;
    }
    case "snapshot":
      view(action.title);
      return "";
    default: {
      const unreachable: never = action;
      return unreachable;
    }
  }
}

stepsOf(SESSION).forEach((text, index) => {
  const step = index + 1;
  try {
    const note = perform(parseStep(text, step));
    if (note !== "") {
      console.log(`   ${step} "${text}": ${note}`);
    }
  } catch (error) {
    if (error instanceof OrderRejected) {
      console.log(`   ${step} "${text}" rejected (${error.reason}): ${error.message}`);
    } else if (error instanceof ScriptError) {
      console.log(`   ${error.step} ${error.name}: ${error.message}`);
    } else {
      throw error;
    }
  }
});
stopGathering();

// A removed listener hears nothing more; the others still do.
book.submit({ kind: "limit", trader: "cho", side: "buy", quantity: 2, price: 103 });
console.log(`after the gatherer left: it holds ${recent.length} trades, the statistics count ${stats.count}`);

// The close: prices, accounts, and the checks that tie them together.
console.log(`volume ${stats.volume}, turnover ${stats.turnover}, VWAP ${stats.vwap}, low ${stats.low}, high ${stats.high}, last ${stats.last}`);
interface Column {
  readonly title: string;
  readonly value: (account: Account) => number;
}
const columns: ReadonlyArray<Column> = [
  { title: "position", value: (account) => account.position },
  { title: "cash", value: (account) => account.cash },
  { title: "made", value: (account) => account.made },
  { title: "taken", value: (account) => account.taken },
  { title: `at ${stats.last}`, value: (account) => account.cash + account.position * stats.last },
];
const cells = (name: string, values: ReadonlyArray<string>): string =>
  `${name.padEnd(7)}${values.map((value) => value.padStart(9)).join("")}`;
console.log(cells("trader", columns.map((column) => column.title)));
for (const account of ledger.rows) {
  console.log(cells(account.trader, columns.map((column) => String(column.value(account)))));
}
console.log(cells("total", columns.map((column) => String(ledger.total(column.value)))));
const replayed = new Ledger();
book.log.forEach((event) => replayed.record(event));
const digest = (accounts: Ledger): string => accounts.rows.map((a) => `${a.trader} ${a.position} ${a.cash}`).join(", ");
const refusals = book.log.filter((event) => event.kind === "rejected").length;
console.log(`the log holds ${book.log.length} events, ${refusals} of them rejections; replayed, it gives the same accounts: ${digest(replayed) === digest(ledger)}`);
console.log(
  `quantity: ${activity.accepted} accepted, ${activity.amendedBy} by amendment, ${activity.traded} traded (off two orders each), ` +
    `${activity.withdrawn} withdrawn: ${activity.expectedOpen} open; the book holds ${book.openQuantity}`,
);
