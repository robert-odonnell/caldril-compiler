import type { FieldProblem } from "./errors.ts";

export interface Card {
  readonly number: string;
  readonly expMonth: number;
  readonly expYear: number;
  readonly holder: string;
}

export interface PaymentRequest {
  readonly idempotencyKey: string;
  readonly customer: string;
  readonly card: Card;
  readonly amountCents: number;
  readonly currency: string;
}

export interface YearMonth {
  readonly year: number;
  readonly month: number;
}

export type Brand = "visa" | "mastercard" | "amex" | "unknown";

const CURRENCIES: readonly string[] = ["EUR", "USD", "GBP"];

// The decimal digits of `text`, or nothing if it holds any other character.
function digitsOf(text: string): number[] | undefined {
  const digits: number[] = [];
  for (const character of text) {
    const code = character.codePointAt(0) ?? 0;
    if (code < 48 || code > 57) return undefined;
    digits.push(code - 48);
  }
  return digits;
}

// The Luhn check: from the right, every second digit is doubled, and the digit sum ends in 0.
export function luhnValid(number: string): boolean {
  const digits = digitsOf(number);
  if (digits === undefined || digits.length < 2) return false;
  let sum = 0;
  let doubled = false;
  for (let i = digits.length - 1; i >= 0; i--) {
    const digit = doubled ? digits[i] * 2 : digits[i];
    sum += digit > 9 ? digit - 9 : digit;
    doubled = !doubled;
  }
  return sum % 10 === 0;
}

export function brandOf(number: string): Brand {
  const digits = digitsOf(number);
  if (digits === undefined || digits.length < 2) return "unknown";
  const prefix = digits[0] * 10 + digits[1];
  if (digits[0] === 4 && (digits.length === 13 || digits.length === 16)) return "visa";
  if (digits.length === 16 && prefix >= 51 && prefix <= 55) return "mastercard";
  if (digits.length === 15 && (prefix === 34 || prefix === 37)) return "amex";
  return "unknown";
}

export function masked(number: string): string {
  return `${brandOf(number)} *${number.slice(-4)}`;
}

export function money(cents: number): string {
  return `${Math.floor(cents / 100)}.${String(cents % 100).padStart(2, "0")}`;
}

// Every problem of a request, not only the first: the caller fixes them all at once.
export function validate(request: PaymentRequest, today: YearMonth): FieldProblem[] {
  const problems: FieldProblem[] = [];
  const card = request.card;
  if (!Number.isInteger(request.amountCents) || request.amountCents <= 0) {
    problems.push({ field: "amount", problem: "not positive" });
  }
  if (!CURRENCIES.includes(request.currency)) {
    problems.push({ field: "currency", problem: `${request.currency} unsupported` });
  }
  if (digitsOf(card.number) === undefined) {
    problems.push({ field: "card.number", problem: "not all digits" });
  } else if (!luhnValid(card.number)) {
    problems.push({ field: "card.number", problem: "Luhn check fails" });
  } else if (brandOf(card.number) === "unknown") {
    problems.push({ field: "card.number", problem: "unknown brand" });
  }
  if (card.expMonth < 1 || card.expMonth > 12) {
    problems.push({ field: "card.expiry", problem: `no month ${card.expMonth}` });
  } else if (card.expYear < today.year || (card.expYear === today.year && card.expMonth < today.month)) {
    problems.push({ field: "card.expiry", problem: `expired ${String(card.expMonth).padStart(2, "0")}/${card.expYear}` });
  }
  if (card.holder.trim() === "") {
    problems.push({ field: "card.holder", problem: "missing" });
  }
  return problems;
}
