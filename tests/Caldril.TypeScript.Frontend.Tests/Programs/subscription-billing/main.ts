import { Card } from "./account.ts";
import { Biller } from "./billing.ts";
import type { Invoice } from "./billing.ts";
import { BillingError } from "./errors.ts";
import { CYCLE_DAYS, formatCents } from "./money.ts";
import { Catalog, FlatPlan, PerSeatPlan, TieredPlan } from "./plans.ts";

const catalog = new Catalog(
  [
    new FlatPlan("starter", "Starter", 2900, 3),
    new PerSeatPlan("team", "Team", 1500, 2),
    new TieredPlan("scale", "Scale", [
      { upTo: 10, unitPrice: 1400 },
      { upTo: 50, unitPrice: 1100 },
      { upTo: Infinity, unitPrice: 900 },
    ]),
  ],
  [
    { code: "support", name: "Priority support", unitPrice: 4900 },
    { code: "storage", name: "Storage pack", unitPrice: 500 },
  ],
  [
    { code: "WELCOME20", discount: { kind: "percent", percent: 20 }, cycles: 3, expiresOn: 90 },
    { code: "LAUNCH50", discount: { kind: "fixed", amount: 5000 }, cycles: 2, expiresOn: 120 },
  ],
);
const biller = new Biller(catalog);

/** Day, account, plan, seats bought, seats in use, trial days, and a card when it will decline. */
const signUps: ReadonlyArray<[number, string, string, number, number, number, Card | undefined]> = [
  [1, "Acme", "team", 4, 4, 0, undefined],
  [5, "Birch", "starter", 3, 2, 14, undefined],
  [12, "Cedar", "scale", 25, 22, 0, undefined],
  [20, "Dune", "team", 3, 3, 0, new Card(110, 118)],
  [33, "Elm", "starter", 3, 1, 7, new Card(160, 400)],
  [45, "Fjord", "team", 10, 6, 0, undefined],
  [60, "Glade", "scale", 12, 9, 30, undefined],
  [95, "Heath", "starter", 3, 3, 0, undefined],
];

const changes: ReadonlyArray<[number, string, (day: number) => string]> = [
  [10, "Birch redeems WELCOME20", (day) => biller.redeem("Birch", day, "WELCOME20")],
  [20, "Cedar redeems LAUNCH50", (day) => biller.redeem("Cedar", day, "LAUNCH50")],
  [40, "Cedar adds priority support", (day) => biller.addAddOn("Cedar", day, "support", 1)],
  [80, "Glade cancels", (day) => biller.cancel("Glade", day)],
  [100, "Acme goes from 4 to 7 seats", (day) => biller.changePlan("Acme", day, "team", 7)],
  [100, "Fjord redeems WELCOME20", (day) => biller.redeem("Fjord", day, "WELCOME20")],
  [130, "Fjord goes from 10 to 4 seats", (day) => biller.changePlan("Fjord", day, "team", 4)],
  [130, "Fjord goes from 10 to 6 seats", (day) => biller.changePlan("Fjord", day, "team", 6)],
  [140, "Cedar moves to Starter", (day) => biller.changePlan("Cedar", day, "starter", 3)],
  [150, "Cedar goes from 25 to 60 seats", (day) => biller.changePlan("Cedar", day, "scale", 60)],
  [170, "Heath moves to Scale, 8 seats", (day) => biller.changePlan("Heath", day, "scale", 8)],
  [180, "Heath adds 3 storage packs", (day) => biller.addAddOn("Heath", day, "storage", 3)],
  [200, "Birch moves to Team, 5 seats", (day) => biller.changePlan("Birch", day, "team", 5)],
  [250, "Fjord cancels", (day) => biller.cancel("Fjord", day)],
  [300, "Heath cancels", (day) => biller.cancel("Heath", day)],
  [320, "Heath adds priority support", (day) => biller.addAddOn("Heath", day, "support", 1)],
];

function sumOf(invoices: ReadonlyArray<Invoice>): number {
  return invoices.reduce((sum, invoice) => sum + invoice.total, 0);
}

function inMonth(day: number | undefined, monthEnd: number): boolean {
  return day !== undefined && day > monthEnd - CYCLE_DAYS && day <= monthEnd;
}

let billedInMonths = 0;

/** One row of the monthly table, taken on the last day of the month. */
function monthRow(monthEnd: number): string {
  const paying = biller.accounts.filter((account) => account.paying);
  const mrr = paying.reduce((sum, account) => sum + biller.recurring(account), 0);
  const billed = sumOf(biller.invoices.filter((invoice) => inMonth(invoice.day, monthEnd)));
  const paidNow = biller.invoices.filter((invoice) => invoice.status === "paid" && inMonth(invoice.attempts.at(-1), monthEnd));
  const ended = biller.accounts.filter((account) => inMonth(account.endedOn, monthEnd));
  billedInMonths += billed;
  const figures = [paying.length.toString(), formatCents(mrr), formatCents(billed), formatCents(sumOf(paidNow))];
  const month = (monthEnd / CYCLE_DAYS).toString().padStart(5);
  const endings = ended.map((account) => `${account.id} ${account.status}`).join(", ");
  return `${month}${figures.map((figure) => figure.padStart(10)).join("")}  ${endings}`.trimEnd();
}

const monthRows: string[] = [];
for (let day = 1; day <= 12 * CYCLE_DAYS; day++) {
  biller.runDay(day);
  for (const [on, id, plan, seats, inUse, trialDays, card] of signUps) {
    if (on === day) {
      biller.signUp(day, id, plan, seats, inUse, trialDays, card);
    }
  }
  for (const [on, label, run] of changes) {
    if (on === day) {
      try {
        console.log(`day ${day}, ${label}: ${run(day)}`);
      } catch (error) {
        if (!(error instanceof BillingError)) {
          throw error;
        }
        console.log(`day ${day}, ${label}: refused, ${error.name}: ${error.message}`);
      }
    }
  }
  if (day % CYCLE_DAYS === 0) {
    monthRows.push(monthRow(day));
  }
}

function show(invoice: Invoice): void {
  const state = `${invoice.status} after ${invoice.attempts.length} attempt${invoice.attempts.length === 1 ? "" : "s"}`;
  console.log(`${invoice.number} day ${invoice.day} ${invoice.account.id}: ${formatCents(invoice.total)}, ${state}`);
  for (const line of invoice.lines) {
    console.log(`    ${line.text.padEnd(62)}${formatCents(line.amount).padStart(9)}`);
  }
}

const all = biller.invoices;
const selected = [
  all.find((invoice) => invoice.account.id === "Birch"),
  all.find((invoice) => invoice.account.id === "Acme" && invoice.day === 100),
  all.find((invoice) => invoice.account.id === "Cedar" && invoice.day === 42),
  all.find((invoice) => invoice.account.id === "Fjord" && invoice.day === 135),
];
for (const invoice of selected) {
  if (invoice !== undefined) {
    show(invoice);
  }
}
for (const invoice of all.filter((candidate) => candidate.attempts.length > 1)) {
  console.log(`${invoice.number} ${invoice.account.id}: charged on days ${invoice.attempts.join(", ")}, ${invoice.status}`);
}

console.log("month    paying       MRR    billed collected  ended");
for (const row of monthRows) {
  console.log(row);
}

const billed = sumOf(all);
const paid = sumOf(all.filter((invoice) => invoice.status === "paid"));
const writtenOff = sumOf(all.filter((invoice) => invoice.status === "written-off"));
const byPlan = new Map<string, number>();
for (const invoice of all) {
  byPlan.set(invoice.planCode, (byPlan.get(invoice.planCode) ?? 0) + invoice.total);
}
const planTotals = [...byPlan].map(([code, total]) => `${code} ${formatCents(total)}`);
const planSum = [...byPlan.values()].reduce((sum, total) => sum + total, 0);
console.log(`billed by plan: ${planTotals.join(", ")}; sums to the total: ${planSum === billed}`);
const settled = `${formatCents(paid)} paid + ${formatCents(writtenOff)} written off: ${billed === paid + writtenOff}`;
console.log(`${all.length} invoices, ${formatCents(billed)} billed = ${settled}; the months sum to it: ${billedInMonths === billed}`);
const ended = biller.accounts.filter((account) => account.closed);
const neverPaid = ended.filter((account) => !all.some((invoice) => invoice.account === account));
const credit = biller.accounts.reduce((sum, account) => sum + account.credit, 0);
const churn = `${ended.length - neverPaid.length} of ${biller.accounts.length - neverPaid.length} paying accounts ended`;
console.log(`churn: ${churn}, ${neverPaid.length} trial never converted; unused credit ${formatCents(credit)}`);
