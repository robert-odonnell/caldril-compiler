// Immutable sorted runs with a sparse index and a Bloom filter, and the k-way merge that
// compaction and range scans share.
import { BloomFilter } from "./bloom.ts";

export type Slot = { readonly kind: "value"; readonly value: string } | { readonly kind: "tombstone" };

export interface Entry {
  readonly key: string;
  readonly seq: number; // the write's sequence number: among entries for one key the highest wins
  readonly slot: Slot;
}

export interface ReadStats {
  rangeSkips: number; // runs skipped because the key lies outside their key range
  filterChecks: number;
  filterNegatives: number; // runs skipped because the filter ruled the key out
  falsePositives: number; // the filter said "maybe" but the run did not hold the key
  blocksRead: number;
}

// The index of the first item whose key is not below `key`.
export function lowerBound<T>(items: readonly T[], key: string, keyOf: (item: T) => string): number {
  let low = 0;
  let high = items.length;
  while (low < high) {
    const middle = (low + high) >>> 1;
    if (keyOf(items[middle]) < key) {
      low = middle + 1;
    } else {
      high = middle;
    }
  }
  return low;
}

export class SortedRun {
  readonly id: number;
  readonly entries: readonly Entry[];
  readonly first: string;
  readonly last: string;
  private readonly blockSize: number;
  private readonly index: [string, number][] = []; // the first key of each block and where it starts
  private readonly filter: BloomFilter;

  // `entries` must be sorted by key, without repeats, and not empty.
  constructor(id: number, entries: readonly Entry[], blockSize: number, bitsPerKey: number) {
    if (entries.length === 0) {
      throw new Error("a sorted run cannot be empty");
    }
    this.id = id;
    this.entries = entries;
    this.first = entries[0].key;
    this.last = entries[entries.length - 1].key;
    this.blockSize = blockSize;
    this.filter = new BloomFilter(entries.length, bitsPerKey);
    for (let start = 0; start < entries.length; start += blockSize) {
      this.index.push([entries[start].key, start]);
    }
    for (const entry of entries) {
      this.filter.add(entry.key);
    }
  }

  get tombstones(): number {
    return this.entries.filter((entry) => entry.slot.kind === "tombstone").length;
  }

  get filterFill(): number {
    return Math.round((100 * this.filter.bitsSet) / this.filter.bitCount);
  }

  describe(): string {
    return `#${this.id} ${this.first}..${this.last} ${this.entries.length} entries, ${this.tombstones} tombstones, filter ${this.filterFill}% set`;
  }

  // A point read: key range, then the filter, then one block found through the sparse index.
  lookup(key: string, stats: ReadStats): Entry | undefined {
    if (key < this.first || key > this.last) {
      stats.rangeSkips++;
      return undefined;
    }
    stats.filterChecks++;
    if (!this.filter.mayContain(key)) {
      stats.filterNegatives++;
      return undefined;
    }
    // The block to read is the last one whose first key is not above the key.
    const next = lowerBound(this.index, key, (block) => block[0]);
    const block = next < this.index.length && this.index[next][0] === key ? next : next - 1;
    const start = this.index[block][1];
    stats.blocksRead++;
    for (let i = start; i < Math.min(start + this.blockSize, this.entries.length); i++) {
      if (this.entries[i].key === key) {
        return this.entries[i];
      }
    }
    stats.falsePositives++;
    return undefined;
  }

  // The entries with from <= key < to.
  range(from: string, to: string): Entry[] {
    const keyOf = (entry: Entry): string => entry.key;
    return this.entries.slice(lowerBound(this.entries, from, keyOf), lowerBound(this.entries, to, keyOf));
  }
}

// Merges sorted sources into one sorted list holding, for each key, only its newest entry.
// With `dropTombstones` a key whose newest entry is a tombstone is left out altogether.
// Returns the merged entries and how many entries were left behind.
export function mergeEntries(sources: readonly (readonly Entry[])[], dropTombstones: boolean): [Entry[], number] {
  const heads = sources.map(() => 0);
  const merged: Entry[] = [];
  let total = 0;
  for (const source of sources) {
    total += source.length;
  }
  for (;;) {
    let newest: Entry | undefined = undefined;
    for (let s = 0; s < sources.length; s++) {
      if (heads[s] === sources[s].length) {
        continue;
      }
      const head = sources[s][heads[s]];
      if (newest === undefined || head.key < newest.key || (head.key === newest.key && head.seq > newest.seq)) {
        newest = head;
      }
    }
    if (newest === undefined) {
      return [merged, total - merged.length];
    }
    for (let s = 0; s < sources.length; s++) {
      if (heads[s] < sources[s].length && sources[s][heads[s]].key === newest.key) {
        heads[s]++;
      }
    }
    if (!dropTombstones || newest.slot.kind === "value") {
      merged.push(newest);
    }
  }
}
