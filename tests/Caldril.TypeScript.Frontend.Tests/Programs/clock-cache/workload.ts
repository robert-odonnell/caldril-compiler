// Deterministic reference strings.

class Xorshift {
  private state: number;

  constructor(seed: number) {
    this.state = seed === 0 ? 0x9e3779b9 : seed >>> 0;
  }

  next(): number {
    let x = this.state;
    x ^= x << 13;
    x ^= x >>> 17;
    x ^= x << 5;
    this.state = x >>> 0;
    return this.state;
  }

  below(limit: number): number {
    return this.next() % limit;
  }
}

// A few hot pages take most references; the rest is a long, cold tail.
export function skewed(length: number, hot: number, cold: number, seed: number): number[] {
  const random = new Xorshift(seed);
  const out: number[] = [];
  for (let i = 0; i < length; i++) {
    out.push(random.below(10) < 7 ? random.below(hot) : hot + random.below(cold));
  }
  return out;
}

// A loop over `span` pages with an occasional scan through unrelated pages.
export function loopWithScans(rounds: number, span: number, scanEvery: number, scanLength: number): number[] {
  const out: number[] = [];
  let scanPage = 1000;
  for (let round = 0; round < rounds; round++) {
    for (let page = 0; page < span; page++) {
      out.push(page);
    }
    if ((round + 1) % scanEvery === 0) {
      for (let i = 0; i < scanLength; i++) {
        out.push(scanPage++);
      }
    }
  }
  return out;
}

export function distinct(references: readonly number[]): number {
  return new Set(references).size;
}
