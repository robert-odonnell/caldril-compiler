/** Every subscription cycle, and every month of the simulated year, has 30 days. */
export const CYCLE_DAYS = 30;

export function formatCents(cents: number): string {
  const magnitude = Math.abs(cents);
  const fraction = (magnitude % 100).toString().padStart(2, "0");
  return `${cents < 0 ? "-" : ""}${Math.floor(magnitude / 100)}.${fraction}`;
}

/** The part of a cycle price that `days` of the cycle are worth, rounded half up to the cent. */
export function prorate(amount: number, days: number): number {
  return Math.floor((2 * amount * days + CYCLE_DAYS) / (2 * CYCLE_DAYS));
}

export function percentOf(amount: number, percent: number): number {
  return Math.floor((amount * percent + 50) / 100);
}
