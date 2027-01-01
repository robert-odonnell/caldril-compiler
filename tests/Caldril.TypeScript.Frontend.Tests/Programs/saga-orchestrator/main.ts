import { OutOfStock, PaymentDeclined, RetriesExhausted } from "./errors.ts";
import { BookShipment, ChargePayment, LoadParcel, money, ReserveStock, SendReceipt } from "./orders.ts";
import type { Order, OrderContext } from "./orders.ts";
import { AuditLog, Saga } from "./saga.ts";
import type { Outcome, RetryPolicy, SagaStep } from "./saga.ts";
import { Clock, FaultScript, InventoryService, PaymentService, ShippingService } from "./services.ts";
import type { Fault } from "./services.ts";

interface Scenario {
  readonly order: Order;
  /** Scripted faults by operation, for example ["payments.charge", ["timeout", "busy"]]. */
  readonly faults: readonly (readonly [string, readonly Fault[]])[];
}

interface Report {
  readonly order: Order;
  readonly outcome: Outcome;
  readonly audit: readonly string[];
  readonly state: string;
  readonly elapsed: number;
  readonly calls: number;
  /** Stock and money are all accounted for: nothing was lost or made up. */
  readonly balanced: boolean;
}

const POLICY: RetryPolicy = { maxAttempts: 3, baseDelay: 100 };
const STOCK: readonly (readonly [string, number])[] = [["lamp", 10], ["rope", 3]];
const BALANCES: readonly (readonly [string, number])[] = [["alice", 20000], ["bob", 3000]];

function initial(table: readonly (readonly [string, number])[], key: string): number {
  return table.find(([name]) => name === key)?.[1] ?? 0;
}

/** Runs one order's saga in a world of its own: its own clock, services, outbox and audit log. */
async function runOrder(scenario: Scenario): Promise<Report> {
  const clock = new Clock();
  const script = new FaultScript(scenario.faults);
  const inventory = new InventoryService(clock, script, STOCK);
  const payments = new PaymentService(clock, script, BALANCES);
  const shipping = new ShippingService(clock, script, ["north", "south"]);
  const outbox: string[] = [];
  const log = new AuditLog(clock);
  const steps: SagaStep<OrderContext>[] = [
    new ReserveStock(inventory),
    new ChargePayment(payments),
    new SendReceipt(outbox),
    new BookShipment(shipping),
    new LoadParcel(shipping),
  ];
  const outcome = await new Saga(steps, clock, log, POLICY).run({ order: scenario.order });
  const { sku, customer } = scenario.order;
  const free = inventory.free(sku);
  const held = inventory.held(sku);
  const balance = payments.balance(customer);
  return {
    order: scenario.order,
    outcome,
    audit: log.lines(),
    state:
      `${sku} ${free} free + ${held} held; ${customer} ${money(balance)} + shop ${money(payments.collected)};` +
      ` shipments ${shipping.open}; receipts ${outbox.length}`,
    elapsed: clock.now(),
    calls: inventory.calls + payments.calls + shipping.calls,
    balanced: free + held === initial(STOCK, sku) && balance + payments.collected === initial(BALANCES, customer),
  };
}

function title(order: Order): string {
  return `${order.id} ${order.customer} ${order.quantity} x ${order.sku} to ${order.region}`;
}

/** [the outcome in a few words, what was and was not undone (empty for a completed saga)]. */
function summarize(outcome: Outcome): [string, string] {
  const list = (names: readonly string[]): string => (names.length === 0 ? "nothing" : names.join(", "));
  switch (outcome.status) {
    case "completed":
      return [`completed in ${outcome.steps} steps`, ""];
    case "compensated":
      return [`compensated after ${outcome.failed} failed`, `undone: ${list(outcome.undone)}`];
    case "stuck":
      return [`STUCK after ${outcome.failed} failed`, `undone: ${list(outcome.undone)}; needs attention: ${list(outcome.stranded)}`];
    default: {
      const unreachable: never = outcome;
      return unreachable;
    }
  }
}

/** Why a saga failed, from the fields of the error that stopped it. */
function reason(cause: { readonly name: string; readonly message: string }): string {
  if (cause instanceof RetriesExhausted) {
    return `${cause.name}: ${cause.attempts} attempts, the last a ${cause.last.name} from ${cause.last.service}`;
  }
  if (cause instanceof PaymentDeclined) {
    return `${cause.name} by ${cause.service}: short by ${money(cause.shortBy)}`;
  }
  return cause instanceof OutOfStock ? `${cause.name}: ${cause.missing} short` : `${cause.name}: ${cause.message}`;
}

function order(id: string, customer: string, quantity: number, sku: string, region: string): Order {
  return { id, customer, sku, quantity, unitCents: sku === "lamp" ? 2450 : 800, region };
}

async function main(): Promise<void> {
  console.log("-- one saga at a time, with its audit log");
  const single: Scenario[] = [
    { order: order("A-1", "alice", 2, "lamp", "north"), faults: [] },
    { order: order("A-2", "alice", 1, "lamp", "south"), faults: [["payments.charge", ["timeout", "busy"]]] },
    { order: order("A-3", "alice", 3, "rope", "island"), faults: [["inventory.release", ["timeout"]]] },
    { order: order("A-4", "alice", 1, "lamp", "north"), faults: [["shipping.load", ["broken"]], ["payments.refund", ["broken"]]] },
  ];
  for (const scenario of single) {
    const report = await runOrder(scenario);
    const [headline, detail] = summarize(report.outcome);
    console.log(`${title(report.order)} -> ${headline}`);
    for (const line of report.audit) {
      console.log(`  ${line}`);
    }
    if (detail !== "") {
      console.log(`  ${detail}`);
    }
    console.log(`  state: ${report.state}; balanced ${report.balanced}`);
  }

  console.log("-- five independent sagas joined with Promise.all");
  const batch: Scenario[] = [
    { order: order("B-1", "bob", 2, "lamp", "north"), faults: [] },
    { order: order("B-2", "alice", 11, "lamp", "north"), faults: [] },
    { order: order("B-3", "alice", 2, "rope", "south"), faults: [["inventory.reserve", ["busy", "busy", "busy"]]] },
    { order: order("B-4", "bob", 3, "rope", "south"), faults: [["shipping.book", ["timeout"]]] },
    { order: order("B-5", "alice", 4, "lamp", "north"), faults: [["shipping.load", ["busy", "timeout", "timeout"]]] },
  ];
  const reports = await Promise.all(batch.map((scenario) => runOrder(scenario)));
  const tally = new Map<string, number>();
  for (const report of reports) {
    const outcome = report.outcome;
    tally.set(outcome.status, (tally.get(outcome.status) ?? 0) + 1);
    const undone = outcome.status === "completed" ? 0 : outcome.undone.length;
    console.log(`${title(report.order)} -> ${summarize(outcome)[0]}, ${undone} undone (${report.elapsed} ms, service calls: ${report.calls})`);
    if (outcome.status !== "completed") {
      console.log(`    ${reason(outcome.cause)}`);
    }
  }
  const counts = ["completed", "compensated", "stuck"].map((status) => `${tally.get(status) ?? 0} ${status}`);
  const total = reports.reduce((sum, report) => sum + report.elapsed, 0);
  console.log(`${reports.length} sagas: ${counts.join(", ")}; ${total} ms of simulated time; all balanced ${reports.every((r) => r.balanced)}`);
}

await main();
