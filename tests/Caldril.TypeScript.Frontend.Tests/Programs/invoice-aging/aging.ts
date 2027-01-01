import type { Invoice, Ledger } from "./ledger.ts";
import { column, rateOf } from "./money.ts";

export const BUCKETS: ReadonlyArray<string> = ["current", "1-30", "31-60", "61-90", "over 90"];

export function bucketOf(daysOverdue: number): number {
  if (daysOverdue <= 0) {
    return 0;
  }
  return Math.min(4, Math.ceil(daysOverdue / 30));
}

export interface AgingRow {
  readonly label: string;
  readonly buckets: ReadonlyArray<number>;
  readonly total: number;
}

/** Open amounts per customer at the end of day `asOf`, by how long past due they were then. */
export function ageReceivables(invoices: ReadonlyArray<Invoice>, asOf: number): AgingRow[] {
  const byCustomer = new Map<string, number[]>();
  for (const invoice of invoices) {
    const open = invoice.openAsOf(asOf);
    if (open === 0) {
      continue;
    }
    let buckets = byCustomer.get(invoice.customerId);
    if (buckets === undefined) {
      buckets = BUCKETS.map(() => 0);
      byCustomer.set(invoice.customerId, buckets);
    }
    buckets[bucketOf(asOf - invoice.dueOn)] += open;
  }
  const rows: AgingRow[] = [];
  for (const [customerId, buckets] of byCustomer) {
    rows.push({ label: customerId, buckets, total: buckets.reduce((sum, value) => sum + value, 0) });
  }
  return rows.sort((a, b) => (a.label < b.label ? -1 : a.label > b.label ? 1 : 0));
}

export function totalRow(rows: ReadonlyArray<AgingRow>, label: string): AgingRow {
  const buckets = BUCKETS.map((_, index) => rows.reduce((sum, row) => sum + row.buckets[index], 0));
  return { label, buckets, total: rows.reduce((sum, row) => sum + row.total, 0) };
}

export function renderAging(row: AgingRow): string {
  const cells = row.buckets.map((value) => column(value, 10, true)).join("");
  return `  ${row.label.padEnd(14)}${cells}${column(row.total, 11)}`;
}

export type Fee =
  | { readonly kind: "none" }
  | { readonly kind: "percent"; readonly basisPoints: number; readonly minimum: number }
  | { readonly kind: "flat"; readonly amount: number };

export interface DunningStep {
  readonly level: number;
  readonly afterDays: number;
  readonly label: string;
  readonly fee: Fee;
}

export const DUNNING_STEPS: ReadonlyArray<DunningStep> = [
  { level: 1, afterDays: 10, label: "reminder", fee: { kind: "none" } },
  { level: 2, afterDays: 30, label: "second notice", fee: { kind: "percent", basisPoints: 150, minimum: 1000 } },
  { level: 3, afterDays: 60, label: "final notice", fee: { kind: "flat", amount: 4000 } },
];

function feeFor(fee: Fee, open: number): number {
  switch (fee.kind) {
    case "none":
      return 0;
    case "percent":
      return Math.max(fee.minimum, rateOf(open, fee.basisPoints));
    case "flat":
      return fee.amount;
    default: {
      const unreachable: never = fee;
      return unreachable;
    }
  }
}

export interface Notice {
  readonly invoice: Invoice;
  readonly step: DunningStep;
  readonly fromLevel: number;
  readonly daysOverdue: number;
  readonly feeInvoice: Invoice | undefined;
}

/**
 * Raises each overdue sale invoice to the highest step it has reached and charges that
 * step's fee as a new invoice. Late-fee invoices are never dunned themselves.
 */
export function runDunning(ledger: Ledger, day: number, steps: ReadonlyArray<DunningStep>): Notice[] {
  const notices: Notice[] = [];
  for (const invoice of ledger.invoices) {
    if (invoice.kind !== "sale" || invoice.settled) {
      continue;
    }
    const daysOverdue = day - invoice.dueOn;
    const step = steps.filter((candidate) => daysOverdue >= candidate.afterDays).at(-1);
    if (step === undefined || step.level <= invoice.dunningLevel) {
      continue;
    }
    const fee = feeFor(step.fee, invoice.open);
    let feeInvoice: Invoice | undefined;
    if (fee > 0) {
      const description = `late fee, ${step.label} on ${invoice.id}`;
      const lines = [{ description, quantity: 1, unitPrice: fee, taxBp: 0 }];
      feeInvoice = ledger.issue(invoice.customerId, day, lines, "late-fee", description);
    }
    notices.push({ invoice, step, fromLevel: invoice.dunningLevel, daysOverdue, feeInvoice });
    invoice.dunningLevel = step.level;
  }
  return notices;
}
