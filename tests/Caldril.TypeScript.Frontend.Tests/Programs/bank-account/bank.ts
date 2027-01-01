import { type Account, CheckingAccount, SavingsAccount } from "./accounts.ts";
import { AccountNotFoundError } from "./errors.ts";
import type { TransactionKind, Cents } from "./money.ts";

export class Bank {
  private readonly accounts = new Map<string, Account>();
  private sequence = 1000;

  constructor(readonly name: string) {}

  private nextId(prefix: string): string {
    this.sequence++;
    return `${prefix}-${this.sequence}`;
  }

  openChecking(owner: string, overdraft: Cents): CheckingAccount {
    const account = new CheckingAccount(this.nextId("CHK"), owner, overdraft);
    this.accounts.set(account.id, account);
    return account;
  }

  openSavings(owner: string, rate: number): SavingsAccount {
    const account = new SavingsAccount(this.nextId("SAV"), owner, rate);
    this.accounts.set(account.id, account);
    return account;
  }

  get(id: string): Account {
    const account = this.accounts.get(id);
    if (account === undefined) {
      throw new AccountNotFoundError(id);
    }
    return account;
  }

  transfer(fromId: string, toId: string, amount: Cents): void {
    const from = this.get(fromId);
    const to = this.get(toId);
    from.sendTransfer(amount, to.id);
    to.receiveTransfer(amount, from.id);
  }

  closeMonth(): void {
    for (const account of this.accounts.values()) {
      account.endOfMonth();
    }
  }

  totalDeposits(): Cents {
    let total = 0;
    this.accounts.forEach((account) => {
      total += account.balance;
    });
    return total;
  }

  countByKind(): Map<TransactionKind, number> {
    const counts = new Map<TransactionKind, number>();
    for (const account of this.accounts.values()) {
      for (const t of account.transactions) {
        counts.set(t.kind, (counts.get(t.kind) ?? 0) + 1);
      }
    }
    return counts;
  }

  all(): Account[] {
    return [...this.accounts.values()];
  }
}
