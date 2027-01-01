import { List } from "./list.ts";

export class Sample {
  private readonly values = new List<number>();

  add(...values: number[]): this {
    for (const value of values) {
      this.values.add(value);
    }
    return this;
  }

  get count(): number {
    return this.values.length();
  }

  sorted(): number[] {
    const out: number[] = [];
    for (let i = 0; i < this.values.length(); i++) {
      out.push(this.values.get(i));
    }
    return out.sort((a, b) => a - b);
  }

  sum(): number {
    let total = 0;
    for (let i = 0; i < this.values.length(); i++) {
      total += this.values.get(i);
    }
    return total;
  }

  mean(): number {
    return this.sum() / this.count;
  }

  variance(): number {
    const mean = this.mean();
    let squares = 0;
    for (let i = 0; i < this.values.length(); i++) {
      const d = this.values.get(i) - mean;
      squares += d * d;
    }
    return squares / (this.count - 1);
  }

  standardDeviation(): number {
    return Math.sqrt(this.variance());
  }

  geometricMean(): number {
    let logs = 0;
    for (let i = 0; i < this.values.length(); i++) {
      logs += Math.log(this.values.get(i));
    }
    return Math.exp(logs / this.count);
  }

  percentile(p: number): number {
    const sorted = this.sorted();
    const rank = (p / 100) * (sorted.length - 1);
    const low = Math.floor(rank);
    const high = Math.ceil(rank);
    const lower = sorted.at(low);
    const upper = sorted.at(high);
    if (lower === undefined || upper === undefined) throw new RangeError("Missing percentile");
    return lower + (upper - lower) * (rank - low);
  }

  median(): number {
    return this.percentile(50);
  }

  histogram(buckets: number): { from: number; to: number; count: number }[] {
    const sorted = this.sorted();
    const low = sorted.at(0);
    const high = sorted.at(-1);
    if (low === undefined || high === undefined) return [];
    const width = (high - low) / buckets;
    const counts: { count: number }[] = [];
    for (let i = 0; i < buckets; i++) {
      counts.push({ count: 0 });
    }
    for (const value of sorted) {
      const index = Math.min(buckets - 1, Math.floor((value - low) / width));
      const bucket = counts.at(index);
      if (bucket === undefined) throw new RangeError("Missing bucket");
      bucket.count++;
    }
    return counts.map(({ count }, i) => ({ from: low + i * width, to: low + (i + 1) * width, count }));
  }

  has(value: number): boolean {
    return this.values.contains(value);
  }
}

export function correlation(xs: number[], ys: number[]): number {
  const n = xs.length;
  const meanX = xs.reduce((a, b) => a + b, 0) / n;
  const meanY = ys.reduce((a, b) => a + b, 0) / n;
  let covariance = 0;
  let varianceX = 0;
  let varianceY = 0;
  for (let i = 0; i < n; i++) {
    const x = xs.at(i);
    const y = ys.at(i);
    if (x === undefined || y === undefined) throw new RangeError("Missing sample");
    covariance += (x - meanX) * (y - meanY);
    varianceX += (x - meanX) ** 2;
    varianceY += (y - meanY) ** 2;
  }
  return covariance / Math.sqrt(varianceX * varianceY);
}
