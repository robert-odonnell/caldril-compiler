import { MAX_MATCH, MIN_MATCH, WINDOW_SIZE } from "./tokens.ts";
import type { Token } from "./tokens.ts";

export interface Match {
  readonly distance: number;
  /** Zero when nothing of at least MIN_MATCH bytes was found. */
  readonly length: number;
}

const NO_MATCH: Match = { distance: 0, length: 0 };
const HASH_SIZE = 1024;

/** Finds, for a position, the longest earlier occurrence of the bytes that start there. */
export abstract class Matcher {
  /** Byte comparisons made so far: what the search costs. */
  comparisons = 0;
  protected readonly data: readonly number[];

  constructor(data: readonly number[]) {
    this.data = data;
  }

  /** The longest match that starts inside the window before `pos`; of equally long ones, the nearest. */
  find(pos: number): Match {
    const limit = Math.min(MAX_MATCH, this.data.length - pos);
    return limit < MIN_MATCH ? NO_MATCH : this.search(pos, limit);
  }

  protected abstract search(pos: number, limit: number): Match;

  /** `best`, or the match at `candidate` when that one is longer. A match may run into the bytes it copies to. */
  protected improve(best: Match, candidate: number, pos: number, limit: number): Match {
    let length = 0;
    while (length < limit && this.data[candidate + length] === this.data[pos + length]) length += 1;
    this.comparisons += length < limit ? length + 1 : length;
    return length >= MIN_MATCH && length > best.length ? { distance: pos - candidate, length } : best;
  }
}

/** Tries every position of the window. Slow, and obviously right. */
export class BruteForceMatcher extends Matcher {
  protected override search(pos: number, limit: number): Match {
    let best = NO_MATCH;
    for (let candidate = pos - 1; candidate >= 0 && pos - candidate <= WINDOW_SIZE && best.length < limit; candidate--) {
      best = this.improve(best, candidate, pos, limit);
    }
    return best;
  }
}

/** Tries only the earlier positions whose first three bytes have the same hash, newest first. */
export class HashChainMatcher extends Matcher {
  /** head[h] is the latest position hashed to h; previous[p] is the one before p in the same chain; -1 ends it. */
  private readonly head: number[] = new Array<number>(HASH_SIZE).fill(-1);
  private readonly previous: number[] = [];

  private hash(pos: number): number {
    return ((this.data[pos] << 6) ^ (this.data[pos + 1] << 3) ^ this.data[pos + 2]) & (HASH_SIZE - 1);
  }

  protected override search(pos: number, limit: number): Match {
    // Positions enter the chains only once the search has passed them, so a candidate is always earlier.
    for (let enter = this.previous.length; enter < pos; enter++) {
      const slot = this.hash(enter);
      this.previous.push(this.head[slot]);
      this.head[slot] = enter;
    }
    let best = NO_MATCH;
    let candidate = this.head[this.hash(pos)];
    while (candidate >= 0 && pos - candidate <= WINDOW_SIZE && best.length < limit) {
      best = this.improve(best, candidate, pos, limit);
      candidate = this.previous[candidate];
    }
    return best;
  }
}

/**
 * Greedy parsing takes the longest match at every position. Lazy parsing first looks one byte
 * further: when the match there is longer, this byte goes out as a literal instead.
 */
export function tokenize(data: readonly number[], matcher: Matcher, lazy: boolean): Token[] {
  const tokens: Token[] = [];
  let pos = 0;
  let match = matcher.find(0);
  while (pos < data.length) {
    const next = lazy && match.length > 0 ? matcher.find(pos + 1) : undefined;
    if (match.length === 0 || (next !== undefined && next.length > match.length)) {
      tokens.push({ kind: "literal", byte: data[pos] });
      pos += 1;
      match = next ?? matcher.find(pos);
    } else {
      tokens.push({ kind: "match", distance: match.distance, length: match.length });
      pos += match.length;
      match = matcher.find(pos);
    }
  }
  return tokens;
}
