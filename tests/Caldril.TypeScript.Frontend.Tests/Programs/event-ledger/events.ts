// Amounts are integer cents throughout.

export type AccountEvent =
  | { readonly type: "opened"; readonly owner: string; readonly overdraftLimit: number }
  | { readonly type: "deposited"; readonly amount: number; readonly reference: string }
  | { readonly type: "withdrawn"; readonly amount: number; readonly reference: string }
  | { readonly type: "transfer-out"; readonly amount: number; readonly to: string; readonly transferId: number }
  | { readonly type: "transfer-in"; readonly amount: number; readonly from: string; readonly transferId: number }
  | { readonly type: "limit-changed"; readonly overdraftLimit: number }
  | { readonly type: "frozen"; readonly reason: string }
  | { readonly type: "unfrozen" }
  | { readonly type: "closed" };

export type EventType = AccountEvent["type"];

export interface Recorded {
  readonly accountId: string;
  // The position of the event in its account's stream, from 1.
  readonly version: number;
  // The position of the event in the whole store, from 1.
  readonly sequence: number;
  readonly event: AccountEvent;
}

export function formatCents(cents: number): string {
  const sign = cents < 0 ? "-" : "";
  const absolute = Math.abs(cents);
  const whole = Math.floor(absolute / 100);
  const fraction = absolute % 100;
  let digits = String(whole);
  let grouped = "";
  while (digits.length > 3) {
    grouped = "," + digits.slice(digits.length - 3) + grouped;
    digits = digits.slice(0, digits.length - 3);
  }
  return sign + digits + grouped + "." + String(fraction).padStart(2, "0");
}

export function describeEvent(event: AccountEvent): string {
  switch (event.type) {
    case "opened":
      return "opened for " + event.owner + " (overdraft " + formatCents(event.overdraftLimit) + ")";
    case "deposited":
      return "deposit " + formatCents(event.amount) + " [" + event.reference + "]";
    case "withdrawn":
      return "withdrawal " + formatCents(event.amount) + " [" + event.reference + "]";
    case "transfer-out":
      return "transfer #" + String(event.transferId) + " of " + formatCents(event.amount) + " to " + event.to;
    case "transfer-in":
      return "transfer #" + String(event.transferId) + " of " + formatCents(event.amount) + " from " + event.from;
    case "limit-changed":
      return "overdraft limit now " + formatCents(event.overdraftLimit);
    case "frozen":
      return "frozen: " + event.reason;
    case "unfrozen":
      return "unfrozen";
    case "closed":
      return "closed";
  }
}
