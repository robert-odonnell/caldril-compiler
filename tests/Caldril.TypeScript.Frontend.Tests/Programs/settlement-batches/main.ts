import {
  Ledger,
  DuplicateReference,
  PostingError,
  type Entry,
} from "./ledger.ts";
import { parseCsv } from "./csv.ts";

class ImportError extends Error {}

interface Outcome {
  ref: string;
  status: "posted" | "duplicate" | "refused";
  detail: string;
}

function decode(ref: string, from: string, to: string, amount: string): Entry {
  const parts = amount.split(".");
  const whole = parts[0];
  const fraction = parts.length === 1 ? "00" : parts[1];
  if (whole === "" || fraction.length !== 2 || parts.length > 2)
    throw new ImportError("invalid amount " + amount);
  for (const ch of whole + fraction)
    if (ch < "0" || ch > "9") throw new ImportError("invalid digit " + ch);
  return { ref, from, to, cents: Number(whole) * 100 + Number(fraction) };
}

function settle(ledger: Ledger, text: string): Outcome[] {
  const outcomes: Outcome[] = [];
  for (const row of parseCsv(text)) {
    const ref = row.reference ?? "";
    try {
      if (ref === "") throw new ImportError("missing reference");
      const entry = decode(
        ref,
        row.debit ?? "",
        row.credit ?? "",
        row.amount ?? "",
      );
      ledger.transfer(entry);
      outcomes.push({
        ref,
        status: "posted",
        detail: `${entry.from}->${entry.to} ${entry.cents}¢`,
      });
    } catch (error) {
      if (error instanceof DuplicateReference)
        outcomes.push({
          ref,
          status: "duplicate",
          detail: "ignored on replay",
        });
      else if (error instanceof PostingError || error instanceof ImportError)
        outcomes.push({ ref, status: "refused", detail: error.message });
      else throw error;
    }
  }
  return outcomes;
}

function reconcile(results: Outcome[]): void {
  const counts = new Map<string, number>();
  for (const { ref, status, detail } of results) {
    counts.set(status, (counts.get(status) ?? 0) + 1);
    console.log(`${ref} ${status}: ${detail}`);
  }
  console.log(
    `batch ${results.length}: ${counts.get("posted") ?? 0} posted, ${counts.get("duplicate") ?? 0} duplicates, ${counts.get("refused") ?? 0} refused`,
  );
}

const ledger = new Ledger();

ledger.open("clearing", 10000);
ledger.open("quay", 0);
ledger.open("market", 0);

const first = `reference,debit,credit,amount
H01,clearing,quay,45.29
H02,quay,market,19.75
H03,market,quay,31.00
H04,quay,market,2.1
H05,market,market,1.00
H06,clearing,market,15`;
const second = `reference,debit,credit,amount
H02,quay,market,19.75
H03,market,quay,31.00
H04,quay,market,2.10
H07,unknown,market,5
H08,quay,clearing,11.03`;

reconcile(settle(ledger, first));
reconcile(settle(ledger, second));
reconcile(settle(ledger, second));

for (const account of ["clearing", "quay", "market"]) {
  console.log(account);
  for (const line of ledger.statement(account)) console.log("  " + line);
}

let debits = 0,
  credits = 0,
  closing = 0;

for (const row of ledger.trialBalance()) {
  debits += row.debits;
  credits += row.credits;
  closing += row.closing;
  console.log(
    `${row.account} turnover ${row.debits} debit ${row.credits} credit`,
  );
}

if (debits !== credits || closing !== 10000)
  throw new Error("settlement out of balance");

console.log("balanced " + closing + " cents across three accounts");
