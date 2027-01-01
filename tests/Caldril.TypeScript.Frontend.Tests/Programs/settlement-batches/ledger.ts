export class DuplicateReference extends Error {}

export class PostingError extends Error {}

export interface Entry {
  ref: string;
  from: string;
  to: string;
  cents: number;
}

export class Ledger {
  private balances = new Map<string, number>();
  private journal: Entry[] = [];
  private references = new Set<string>();

  open(name: string, cents: number): void {
    if (this.balances.has(name) || !Number.isSafeInteger(cents) || cents < 0) {
      throw new PostingError(`cannot open ${name}`);
    }
    this.balances.set(name, cents);
  }

  transfer(entry: Entry): void {
    const { ref, from, to, cents } = entry;
    if (this.references.has(ref)) throw new DuplicateReference(ref);
    const debit = this.balances.get(from);
    const credit = this.balances.get(to);
    if (debit === undefined || credit === undefined || from === to) {
      throw new PostingError("invalid accounts");
    }
    if (!Number.isSafeInteger(cents) || cents <= 0 || debit < cents) {
      throw new PostingError(`cannot debit ${cents} from ${from}`);
    }
    if (!Number.isSafeInteger(credit + cents)) {
      throw new PostingError("credit overflow");
    }
    this.balances.set(from, debit - cents);
    this.balances.set(to, credit + cents);
    this.references.add(ref);
    this.journal.push({ ...entry });
  }

  trialBalance(): {
    account: string;
    debits: number;
    credits: number;
    closing: number;
  }[] {
    const rows: {
      account: string;
      debits: number;
      credits: number;
      closing: number;
    }[] = [];
    for (const [account, closing] of this.balances) {
      let debits = 0,
        credits = 0;
      for (const entry of this.journal) {
        if (entry.from === account) debits += entry.cents;
        if (entry.to === account) credits += entry.cents;
      }
      rows.push({ account, debits, credits, closing });
    }
    return rows;
  }
  statement(account: string): string[] {
    const rows: string[] = [];
    for (const { ref, from, to, cents } of this.journal) {
      if (from === account) rows.push(`${ref} to ${to}: -${cents}`);
      if (to === account) rows.push(`${ref} from ${from}: +${cents}`);
    }
    rows.push(`closing ${this.balances.get(account) ?? 0}`);
    return rows;
  }
}
