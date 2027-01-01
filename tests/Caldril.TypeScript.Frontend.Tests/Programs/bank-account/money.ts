// Amounts are whole cents, so that sums are exact.
export type Cents = number;

export function cents(amount: number): Cents {
  return Math.round(amount * 100);
}

export function formatCents(value: Cents): string {
  const sign = value < 0 ? "-" : "";
  const absolute = Math.abs(value);
  const whole = Math.floor(absolute / 100);
  const fraction = absolute % 100;
  return `${sign}$${whole}.${String(fraction).padStart(2, "0")}`;
}

export enum TransactionKind {
  Deposit = "deposit",
  Withdrawal = "withdrawal",
  TransferIn = "transfer-in",
  TransferOut = "transfer-out",
  Interest = "interest",
  Fee = "fee",
}

export interface Transaction {
  readonly id: number;
  readonly kind: TransactionKind;
  readonly amount: Cents;
  readonly balanceAfter: Cents;
  readonly memo?: string;
}
