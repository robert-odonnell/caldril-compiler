// All money is an integer number of cents.
export function formatCents(cents: number): string {
  const magnitude = Math.abs(cents);
  let digits = String(Math.floor(magnitude / 100));
  let grouped = "";
  while (digits.length > 3) {
    grouped = "," + digits.slice(digits.length - 3) + grouped;
    digits = digits.slice(0, digits.length - 3);
  }
  return (cents < 0 ? "-" : "") + digits + grouped + "." + String(magnitude % 100).padStart(2, "0");
}

// Integer division rounded to the nearest whole, halves upwards.
export function divRound(numerator: number, denominator: number): number {
  return Math.floor((2 * numerator + denominator) / (2 * denominator));
}

// A rate in basis points (hundredths of a percent) of an amount.
export function percentOf(cents: number, basisPoints: number): number {
  return divRound(cents * basisPoints, 10000);
}

export interface Bracket {
  readonly upTo?: number;
  readonly rateBp: number;
}

// Monthly income tax: nothing on the first 1,000.00, then 10%, 20% and 30% on the slices above.
export const MONTHLY_BRACKETS: ReadonlyArray<Bracket> = [
  { upTo: 100000, rateBp: 0 },
  { upTo: 300000, rateBp: 1000 },
  { upTo: 600000, rateBp: 2000 },
  { rateBp: 3000 },
];

export function progressiveTax(taxable: number, brackets: ReadonlyArray<Bracket>): number {
  let tax = 0;
  let floor = 0;
  for (const bracket of brackets) {
    const ceiling = bracket.upTo ?? Math.max(taxable, floor);
    const slice = Math.min(taxable, ceiling) - floor;
    if (slice <= 0) {
      break;
    }
    tax += percentOf(slice, bracket.rateBp);
    floor = ceiling;
  }
  return tax;
}
