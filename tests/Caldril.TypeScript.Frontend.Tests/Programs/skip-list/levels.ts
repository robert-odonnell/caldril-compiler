/** Decides how tall each new tower is. A skip list is only as balanced as this source is fair. */
export interface LevelSource {
  readonly maxLevel: number;
  next(): number;
}

/**
 * Geometric levels from a linear congruential generator: a tower grows one more level with
 * probability 1 / fanout. The state stays below 2^31 and the high bits are the ones used.
 */
export class LcgLevels implements LevelSource {
  readonly maxLevel: number;
  private readonly fanout: number;
  private state: number;

  constructor(seed: number, maxLevel: number, fanout = 2) {
    this.state = seed & 0x7fffffff;
    this.maxLevel = maxLevel;
    this.fanout = fanout;
  }

  private draw(): number {
    this.state = (Math.imul(this.state, 1103515245) + 12345) & 0x7fffffff;
    return this.state >>> 16;
  }

  next(): number {
    let level = 1;
    while (level < this.maxLevel && this.draw() % this.fanout === 0) {
      level += 1;
    }
    return level;
  }
}
