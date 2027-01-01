import { formatCents, type Cents } from "./money.ts";

export class BankError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "BankError";
  }
}

export class InsufficientFundsError extends BankError {
  constructor(
    readonly accountId: string,
    readonly requested: Cents,
    readonly available: Cents,
  ) {
    super(`account ${accountId} cannot pay ${formatCents(requested)}: only ${formatCents(available)} available`);
    this.name = "InsufficientFundsError";
  }
}

export class AccountNotFoundError extends BankError {
  constructor(readonly accountId: string) {
    super(`no account '${accountId}'`);
    this.name = "AccountNotFoundError";
  }
}

export class InvalidAmountError extends BankError {
  constructor(amount: Cents) {
    super(`invalid amount ${formatCents(amount)}`);
    this.name = "InvalidAmountError";
  }
}
