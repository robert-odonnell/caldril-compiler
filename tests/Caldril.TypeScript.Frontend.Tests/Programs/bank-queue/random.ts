// A linear congruential generator over 31-bit integers. The arithmetic stays below
// 2^53, so every step is exact.
export class Random {
  private state: number;

  constructor(seed: number) {
    this.state = seed % 2147483647;
    if (this.state <= 0) {
      this.state += 2147483646;
    }
  }

  next(): number {
    this.state = (this.state * 48271) % 2147483647;
    return this.state;
  }

  // An integer from low to high, both included.
  between(low: number, high: number): number {
    return low + (this.next() % (high - low + 1));
  }

  chance(numerator: number, denominator: number): boolean {
    return this.next() % denominator < numerator;
  }

  pick<T>(items: readonly T[]): T {
    return items[this.next() % items.length];
  }
}
