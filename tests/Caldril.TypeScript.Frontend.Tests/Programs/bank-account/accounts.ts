import { TransactionKind, formatCents, type Cents, type Transaction } from "./money.ts";
import { InsufficientFundsError, InvalidAmountError } from "./errors.ts";

let nextTransactionId = 1;

export interface Statement {
  owner: string;
  lines: string[];
}

export abstract class Account {
  private balanceCents: Cents = 0;
  private readonly history: Transaction[] = [];

  constructor(
    readonly id: string,
    readonly owner: string,
  ) {}

  abstract get type(): string;

  protected abstract available(): Cents;

  get balance(): Cents {
    return this.balanceCents;
  }

  get transactions(): readonly Transaction[] {
    return this.history;
  }

  deposit(amount: Cents, memo?: string): void {
    this.requirePositive(amount);
    this.record(TransactionKind.Deposit, amount, memo);
  }

  withdraw(amount: Cents, memo?: string): void {
    this.requirePositive(amount);
    this.requireAvailable(amount);
    this.record(TransactionKind.Withdrawal, -amount, memo);
  }

  receiveTransfer(amount: Cents, from: string): void {
    this.record(TransactionKind.TransferIn, amount, `from ${from}`);
  }

  sendTransfer(amount: Cents, to: string): void {
    this.requirePositive(amount);
    this.requireAvailable(amount);
    this.record(TransactionKind.TransferOut, -amount, `to ${to}`);
  }

  endOfMonth(): void {}

  statement(): Statement {
    const lines = this.history.map((t) => {
      const memo = t.memo === undefined ? "" : ` (${t.memo})`;
      return `#${String(t.id).padStart(3, "0")} ${t.kind.padEnd(12)} ${formatCents(t.amount).padStart(10)} -> ${formatCents(t.balanceAfter)}${memo}`;
    });
    return { owner: this.owner, lines };
  }

  protected record(kind: TransactionKind, amount: Cents, memo?: string): void {
    this.balanceCents += amount;
    this.history.push({ id: nextTransactionId++, kind, amount, balanceAfter: this.balanceCents, memo });
  }

  private requirePositive(amount: Cents): void {
    if (amount <= 0 || !Number.isInteger(amount)) {
      throw new InvalidAmountError(amount);
    }
  }

  private requireAvailable(amount: Cents): void {
    const available = this.available();
    if (amount > available) {
      throw new InsufficientFundsError(this.id, amount, available);
    }
  }
}

export class CheckingAccount extends Account {
  constructor(id: string, owner: string, private readonly overdraft: Cents) {
    super(id, owner);
  }

  get type(): string {
    return "checking";
  }

  protected available(): Cents {
    return this.balance + this.overdraft;
  }

  override endOfMonth(): void {
    if (this.balance < 0) {
      this.record(TransactionKind.Fee, -1500, "overdraft fee");
    }
  }
}

export class SavingsAccount extends Account {
  private withdrawalsThisMonth = 0;

  constructor(id: string, owner: string, readonly annualRate: number) {
    super(id, owner);
  }

  get type(): string {
    return "savings";
  }

  protected available(): Cents {
    return this.withdrawalsThisMonth >= 2 ? 0 : this.balance;
  }

  override withdraw(amount: Cents, memo?: string): void {
    super.withdraw(amount, memo);
    this.withdrawalsThisMonth++;
  }

  override endOfMonth(): void {
    const interest = Math.round((this.balance * this.annualRate) / 12);
    if (interest > 0) {
      this.record(TransactionKind.Interest, interest, `${this.annualRate * 100}% p.a.`);
    }
    this.withdrawalsThisMonth = 0;
  }
}
