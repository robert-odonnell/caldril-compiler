// Money is an integer number of cents everywhere; rates are basis points (1/100 of a percent).

export function formatCents(cents: number): string {
  const magnitude = Math.abs(cents);
  const digits = Math.floor(magnitude / 100).toString();
  const groups: string[] = [];
  for (let end = digits.length; end > 0; end -= 3) {
    groups.unshift(digits.slice(Math.max(0, end - 3), end));
  }
  const fraction = (magnitude % 100).toString().padStart(2, "0");
  return `${cents < 0 ? "-" : ""}${groups.join(",")}.${fraction}`;
}

/** A rate applied to an amount, rounded half up to the cent. */
export function rateOf(amount: number, basisPoints: number): number {
  return Math.floor((amount * basisPoints + 5000) / 10000);
}

/** A money column: right-aligned, blank for zero when `blankZero` is set. */
export function column(cents: number, width: number, blankZero: boolean = false): string {
  const text = blankZero && cents === 0 ? "" : formatCents(cents);
  return text.padStart(width);
}
