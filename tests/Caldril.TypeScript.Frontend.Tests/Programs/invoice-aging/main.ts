import { BUCKETS, DUNNING_STEPS, ageReceivables, renderAging, runDunning, totalRow } from "./aging.ts";
import { AmountError, CreditExceedsInvoiceError, LedgerError, SettledInvoiceError, UnknownInvoiceError } from "./errors.ts";
import { Ledger, type Allocation, type CreditNoteEntry, type InvoiceLine, type PaymentEntry } from "./ledger.ts";
import { formatCents } from "./money.ts";
import { buildStatement, renderStatementLine } from "./statement.ts";

const ledger = new Ledger();
ledger.addCustomer("NORTH", "Northwind Traders", 30);
ledger.addCustomer("KITE", "Kite & Co", 14);
ledger.addCustomer("OPAL", "Opal Studio", 30);

function item(description: string, quantity: number, unitPrice: number, taxBp: number): InvoiceLine {
  return { description, quantity, unitPrice, taxBp };
}

function parts(allocations: ReadonlyArray<Allocation>, toCredit: number): string {
  const kept = toCredit > 0 ? `; ${formatCents(toCredit)} kept as credit` : "";
  return `${allocations.map((part) => `${part.invoiceId} ${formatCents(part.amount)}`).join(", ")}${kept}`;
}

function invoiced(day: number, customerId: string, lines: ReadonlyArray<InvoiceLine>): void {
  const invoice = ledger.issue(customerId, day, lines);
  const figures = `net ${formatCents(invoice.net)} + tax ${formatCents(invoice.tax)} = ${formatCents(invoice.total)}`;
  console.log(`day ${day}: ${invoice.id} ${customerId}, ${figures}, due day ${invoice.dueOn}`);
}

function paid(entry: PaymentEntry): void {
  const where = parts(entry.allocations, entry.toCredit);
  console.log(`day ${entry.day}: ${entry.ref} ${entry.customerId} pays ${formatCents(entry.amount)} -> ${where}`);
}

function credited(entry: CreditNoteEntry): void {
  const where = parts([{ invoiceId: entry.invoiceId, amount: entry.amount - entry.toCredit }], entry.toCredit);
  const note = `credit note ${formatCents(entry.amount)} (${entry.reason})`;
  console.log(`day ${entry.day}: ${entry.ref} ${entry.customerId} ${note} -> ${where}`);
}

function useCredit(day: number, customerId: string): void {
  const used = parts(ledger.applyCredit(customerId, day), 0);
  console.log(`day ${day}: ${customerId} credit balance used -> ${used}; ${formatCents(ledger.creditBalance(customerId))} left`);
}

const reported = new Map<number, string>();

function aging(asOf: number, perCustomer: boolean): void {
  const rows = ageReceivables(ledger.invoices, asOf);
  const total = renderAging(totalRow(rows, `day ${asOf} total`));
  for (const row of perCustomer ? rows : []) {
    console.log(renderAging(row));
  }
  console.log(total);
  reported.set(asOf, total);
}

function dunning(day: number): void {
  for (const notice of runDunning(ledger, day, DUNNING_STEPS)) {
    const fee = notice.feeInvoice;
    const charged = fee === undefined ? "no fee" : `fee ${formatCents(fee.total)} as ${fee.id}`;
    const levels = `level ${notice.fromLevel} -> ${notice.step.level} (${notice.step.label})`;
    console.log(`day ${day}: dunning ${notice.invoice.id} ${notice.daysOverdue} days overdue, ${levels}, ${charged}`);
  }
}

function refused(action: () => void): void {
  try {
    action();
    console.log("accepted, which is wrong");
  } catch (error) {
    if (!(error instanceof LedgerError)) {
      throw error;
    }
    let detail = "";
    if (error instanceof UnknownInvoiceError || error instanceof SettledInvoiceError) {
      detail = ` [invoice ${error.invoiceId}]`;
    } else if (error instanceof AmountError) {
      detail = ` [amount ${formatCents(error.amount)}]`;
    } else if (error instanceof CreditExceedsInvoiceError) {
      detail = ` [asked ${formatCents(error.requested)}, limit ${formatCents(error.creditable)}]`;
    }
    console.log(`day ${error.day} refused, ${error.name}: ${error.message}${detail}`);
  }
}

invoiced(1, "NORTH", [item("widget", 10, 12000, 2000), item("delivery", 1, 4500, 2000)]);
invoiced(3, "KITE", [item("consulting day", 3, 85000, 2000), item("travel at cost", 1, 12345, 0)]);
invoiced(10, "OPAL", [item("print", 250, 199, 850)]);
invoiced(12, "NORTH", [item("licence", 4, 29999, 2000)]);
invoiced(20, "KITE", [item("retainer", 1, 60000, 2000)]);
paid(ledger.receive("NORTH", 25, 50000, ["INV-0001"]));
paid(ledger.receive("OPAL", 30, 60000));
dunning(30);
console.log(`  ${"aging".padEnd(14)}${BUCKETS.map((name) => name.padStart(10)).join("")}${"open".padStart(11)}`);
aging(30, true);
credited(ledger.creditNote("INV-0002", 35, 102000, "one day not delivered"));
paid(ledger.receive("NORTH", 40, 200000));
invoiced(45, "OPAL", [item("print", 100, 199, 850)]);
useCredit(45, "OPAL");
dunning(50);
aging(60, false);
paid(ledger.receive("KITE", 70, 200000, ["INV-0002"]));
dunning(80);
credited(ledger.creditNote("INV-0004", 90, 50000, "one licence returned"));
useCredit(95, "NORTH");
aging(100, true);
aging(125, false);

const before = ledger.entries.length;
refused(() => ledger.receive("KITE", 126, 10000, ["INV-0099"]));
refused(() => ledger.receive("KITE", 126, 10000, ["INV-0005", "INV-0003"]));
refused(() => ledger.receive("NORTH", 126, 10000, ["INV-0001"]));
refused(() => ledger.receive("OPAL", 127, -2500));
refused(() => ledger.creditNote("INV-0005", 127, 80000, "goodwill"));
console.log(`journal entries before and after the refusals: ${before} and ${ledger.entries.length}`);

const kite = ledger.customer("KITE");
const headings = ["charges", "credits", "balance"].map((heading) => heading.padStart(10)).join("");
console.log(`  ${`Statement for ${kite.name}, days 1 to 125`.padEnd(63)}${headings}`);
for (const line of buildStatement(ledger, kite.id, 125)) {
  console.log(renderStatementLine(line));
}
for (const customer of ledger.customers) {
  const closing = buildStatement(ledger, customer.id, 125).at(-1)?.balance ?? 0;
  const open = ledger.openInvoices(customer.id).reduce((sum, invoice) => sum + invoice.open, 0);
  const credit = ledger.creditBalance(customer.id);
  const owed = `open ${formatCents(open)} less credit ${formatCents(credit)}`;
  console.log(`${customer.id} statement closes at ${formatCents(closing)}; ${owed}: ${closing === open - credit}`);
}

const totals = ledger.totals();
const outstanding = totals.invoiced - totals.received - totals.credited;
const net = totals.open - totals.unappliedCredit;
const movements = `invoiced ${formatCents(totals.invoiced)} - paid ${formatCents(totals.received)} - credited ${formatCents(totals.credited)}`;
console.log(`${movements} = ${formatCents(outstanding)}`);
const balances = `open ${formatCents(totals.open)} - unapplied credit ${formatCents(totals.unappliedCredit)}`;
console.log(`${balances} = ${formatCents(net)}; reconciles: ${outstanding === net}`);
let matching = 0;
for (const [asOf, line] of reported) {
  matching += renderAging(totalRow(ageReceivables(ledger.invoices, asOf), `day ${asOf} total`)) === line ? 1 : 0;
}
const bucketsAgree = totalRow(ageReceivables(ledger.invoices, 125), "").total === totals.open;
console.log(`aging recomputed from dated entries: ${matching} of ${reported.size} reports match; buckets sum to open: ${bucketsAgree}`);
