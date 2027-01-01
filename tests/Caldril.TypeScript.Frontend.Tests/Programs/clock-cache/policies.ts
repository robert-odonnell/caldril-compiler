// Page-replacement policies behind one interface, so the same reference string can
// be replayed against each of them.

export interface Policy {
  readonly name: string;
  // Records a reference to `page`; returns true on a hit.
  reference(page: number): boolean;
  contents(): number[];
}

export class Fifo implements Policy {
  readonly name = "FIFO";
  private readonly capacity: number;
  private readonly queue: number[] = [];

  constructor(capacity: number) {
    this.capacity = capacity;
  }

  reference(page: number): boolean {
    if (this.queue.includes(page)) {
      return true;
    }
    if (this.queue.length === this.capacity) {
      this.queue.shift();
    }
    this.queue.push(page);
    return false;
  }

  contents(): number[] {
    return [...this.queue];
  }
}

// CLOCK, or second chance: frames sit on a ring with a reference bit. The hand
// clears set bits as it passes and evicts the first frame whose bit is clear.
export class Clock implements Policy {
  readonly name = "CLOCK";
  private readonly frames: { page: number; referenced: boolean }[] = [];
  private readonly capacity: number;
  private hand = 0;
  sweeps = 0;

  constructor(capacity: number) {
    this.capacity = capacity;
  }

  reference(page: number): boolean {
    const frame = this.frames.find((f) => f.page === page);
    if (frame !== undefined) {
      frame.referenced = true;
      return true;
    }
    if (this.frames.length < this.capacity) {
      this.frames.push({ page, referenced: false });
      return false;
    }
    while (this.frames[this.hand].referenced) {
      this.frames[this.hand].referenced = false;
      this.hand = (this.hand + 1) % this.capacity;
      this.sweeps++;
    }
    this.frames[this.hand] = { page, referenced: false };
    this.hand = (this.hand + 1) % this.capacity;
    return false;
  }

  contents(): number[] {
    return this.frames.map((f) => f.page);
  }

  describe(): string {
    return this.frames
      .map((f, i) => (i === this.hand ? ">" : "") + String(f.page) + (f.referenced ? "*" : ""))
      .join(" ");
  }
}

// Two queues: a page enters a probation FIFO, and only a second reference while it
// is there (or remembered in the ghost list) promotes it to the protected LRU.
export class TwoQueue implements Policy {
  readonly name = "2Q";
  private readonly probation: number[] = [];
  private readonly ghosts: number[] = [];
  private readonly main: number[] = [];
  private readonly probationSize: number;
  private readonly mainSize: number;
  promotions = 0;

  constructor(capacity: number) {
    this.probationSize = Math.max(1, Math.floor(capacity / 4));
    this.mainSize = capacity - this.probationSize;
  }

  reference(page: number): boolean {
    const inMain = this.main.indexOf(page);
    if (inMain >= 0) {
      this.main.splice(inMain, 1);
      this.main.push(page);
      return true;
    }
    if (this.probation.includes(page)) {
      return true;
    }
    const ghost = this.ghosts.indexOf(page);
    if (ghost >= 0) {
      this.ghosts.splice(ghost, 1);
      if (this.main.length === this.mainSize) {
        this.main.shift();
      }
      this.main.push(page);
      this.promotions++;
      return false;
    }
    if (this.probation.length === this.probationSize) {
      const demoted = this.probation.shift();
      if (demoted !== undefined) {
        this.ghosts.push(demoted);
        if (this.ghosts.length > this.mainSize) {
          this.ghosts.shift();
        }
      }
    }
    this.probation.push(page);
    return false;
  }

  contents(): number[] {
    return [...this.probation, ...this.main];
  }
}

export class Lru implements Policy {
  readonly name = "LRU";
  private readonly capacity: number;
  private readonly pages = new Map<number, true>();

  constructor(capacity: number) {
    this.capacity = capacity;
  }

  reference(page: number): boolean {
    if (this.pages.delete(page)) {
      this.pages.set(page, true);
      return true;
    }
    if (this.pages.size === this.capacity) {
      for (const oldest of this.pages.keys()) {
        this.pages.delete(oldest);
        break;
      }
    }
    this.pages.set(page, true);
    return false;
  }

  contents(): number[] {
    return Array.from(this.pages.keys());
  }
}

// Belady's optimal policy needs the whole future; it is the bound the others are
// measured against.
export function optimalFaults(references: readonly number[], capacity: number): number {
  const frames: number[] = [];
  let faults = 0;
  references.forEach((page, at) => {
    if (frames.includes(page)) {
      return;
    }
    faults++;
    if (frames.length < capacity) {
      frames.push(page);
      return;
    }
    let victim = 0;
    let farthest = -1;
    frames.forEach((candidate, index) => {
      let next = references.indexOf(candidate, at + 1);
      if (next < 0) {
        next = references.length;
      }
      if (next > farthest) {
        farthest = next;
        victim = index;
      }
    });
    frames[victim] = page;
  });
  return faults;
}
