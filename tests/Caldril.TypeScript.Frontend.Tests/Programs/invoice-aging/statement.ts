import type { Entry, Ledger } from "./ledger.ts";
import { column, formatCents } from "./money.ts";

export interface StatementLine {
  readonly day: number;
  readonly ref: string;
  readonly text: string;
  readonly charge: number;
  readonly credit: number;
  readonly balance: number;
}

function describe(entry: Entry): [string, string, number, number] {
  switch (entry.kind) {
    case "invoice": {
      const text = entry.memo === "" ? `invoice, due day ${entry.invoice.dueOn}` : entry.memo;
      return [entry.invoice.id, text, entry.invoice.total, 0];
    }
    case "payment": {
      const kept = entry.toCredit > 0 ? `, ${formatCents(entry.toCredit)} kept as credit` : "";
      return [entry.ref, `payment received${kept}`, 0, entry.amount];
    }
    case "credit-note":
      return [entry.ref, `credit note on ${entry.invoiceId}: ${entry.reason}`, 0, entry.amount];
    case "credit-applied": {
      const used = entry.allocations.map((part) => `${formatCents(part.amount)} to ${part.invoiceId}`);
      return ["credit", `credit balance used: ${used.join(", ")}`, 0, 0];
    }
    default: {
      const unreachable: never = entry;
      return unreachable;
    }
  }
}

/** The customer's account through `throughDay`: every entry with the running balance owed. */
export function buildStatement(ledger: Ledger, customerId: string, throughDay: number): StatementLine[] {
  const lines: StatementLine[] = [];
  let balance = 0;
  for (const entry of ledger.entries) {
    if (entry.customerId === customerId && entry.day <= throughDay) {
      const [ref, text, charge, credit] = describe(entry);
      balance += charge - credit;
      lines.push({ day: entry.day, ref, text, charge, credit, balance });
    }
  }
  return lines;
}

export function renderStatementLine(line: StatementLine): string {
  const amounts = `${column(line.charge, 10, true)}${column(line.credit, 10, true)}${column(line.balance, 10)}`;
  return `  day ${line.day.toString().padStart(3)} ${line.ref.padEnd(9)}${line.text.padEnd(46)}${amounts}`;
}
