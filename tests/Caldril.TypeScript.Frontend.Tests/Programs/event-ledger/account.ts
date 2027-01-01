import type { AccountEvent } from "./events.ts";
import { formatCents } from "./events.ts";

export type Status = "none" | "open" | "frozen" | "closed";

export interface AccountState {
  readonly status: Status;
  readonly owner: string;
  readonly balance: number;
  readonly overdraftLimit: number;
  readonly deposits: number;
  readonly withdrawals: number;
}

export const EMPTY: AccountState = {
  status: "none",
  owner: "",
  balance: 0,
  overdraftLimit: 0,
  deposits: 0,
  withdrawals: 0,
};

// The state after `event`; events are facts, so this never refuses one.
export function apply(state: AccountState, event: AccountEvent): AccountState {
  switch (event.type) {
    case "opened":
      return { ...EMPTY, status: "open", owner: event.owner, overdraftLimit: event.overdraftLimit };
    case "deposited":
      return { ...state, balance: state.balance + event.amount, deposits: state.deposits + 1 };
    case "withdrawn":
      return { ...state, balance: state.balance - event.amount, withdrawals: state.withdrawals + 1 };
    case "transfer-out":
      return { ...state, balance: state.balance - event.amount };
    case "transfer-in":
      return { ...state, balance: state.balance + event.amount };
    case "limit-changed":
      return { ...state, overdraftLimit: event.overdraftLimit };
    case "frozen":
      return { ...state, status: "frozen" };
    case "unfrozen":
      return { ...state, status: "open" };
    case "closed":
      return { ...state, status: "closed" };
  }
}

export function replay(events: readonly AccountEvent[], from: AccountState = EMPTY): AccountState {
  return events.reduce(apply, from);
}

export class CommandRejected extends Error {
  readonly code: string;

  constructor(code: string, message: string) {
    super(message);
    this.name = "CommandRejected";
    this.code = code;
  }
}

export type Command =
  | { readonly kind: "open"; readonly owner: string; readonly overdraftLimit: number }
  | { readonly kind: "deposit"; readonly amount: number; readonly reference: string }
  | { readonly kind: "withdraw"; readonly amount: number; readonly reference: string }
  | { readonly kind: "set-limit"; readonly overdraftLimit: number }
  | { readonly kind: "freeze"; readonly reason: string }
  | { readonly kind: "unfreeze" }
  | { readonly kind: "close" };

function requireAmount(amount: number): void {
  if (!Number.isInteger(amount) || amount <= 0) {
    throw new CommandRejected("bad-amount", "an amount is a positive number of cents");
  }
}

function requireOpen(state: AccountState): void {
  if (state.status === "none") {
    throw new CommandRejected("no-account", "the account does not exist");
  }
  if (state.status === "closed") {
    throw new CommandRejected("closed", "the account is closed");
  }
  if (state.status === "frozen") {
    throw new CommandRejected("frozen", "the account is frozen");
  }
}

export function available(state: AccountState): number {
  return state.balance + state.overdraftLimit;
}

// Decides which events a command produces against the current state, or rejects it.
export function decide(state: AccountState, command: Command): AccountEvent[] {
  switch (command.kind) {
    case "open":
      if (state.status !== "none") {
        throw new CommandRejected("exists", "the account already exists");
      }
      if (command.overdraftLimit < 0) {
        throw new CommandRejected("bad-limit", "an overdraft limit cannot be negative");
      }
      return [{ type: "opened", owner: command.owner, overdraftLimit: command.overdraftLimit }];
    case "deposit":
      requireAmount(command.amount);
      if (state.status === "none" || state.status === "closed") {
        requireOpen(state);
      }
      return [{ type: "deposited", amount: command.amount, reference: command.reference }];
    case "withdraw":
      requireAmount(command.amount);
      requireOpen(state);
      if (command.amount > available(state)) {
        throw new CommandRejected(
          "insufficient",
          "withdrawing " + formatCents(command.amount) + " exceeds the available " + formatCents(available(state)),
        );
      }
      return [{ type: "withdrawn", amount: command.amount, reference: command.reference }];
    case "set-limit":
      requireOpen(state);
      if (command.overdraftLimit < 0) {
        throw new CommandRejected("bad-limit", "an overdraft limit cannot be negative");
      }
      if (state.balance + command.overdraftLimit < 0) {
        throw new CommandRejected("limit-below-debt", "the new limit would not cover the current debt");
      }
      return command.overdraftLimit === state.overdraftLimit
        ? []
        : [{ type: "limit-changed", overdraftLimit: command.overdraftLimit }];
    case "freeze":
      if (state.status === "frozen") {
        return [];
      }
      requireOpen(state);
      return [{ type: "frozen", reason: command.reason }];
    case "unfreeze":
      if (state.status !== "frozen") {
        throw new CommandRejected("not-frozen", "the account is not frozen");
      }
      return [{ type: "unfrozen" }];
    case "close":
      requireOpen(state);
      if (state.balance !== 0) {
        throw new CommandRejected("non-zero", "the balance must be zero to close, it is " + formatCents(state.balance));
      }
      return [{ type: "closed" }];
  }
}
