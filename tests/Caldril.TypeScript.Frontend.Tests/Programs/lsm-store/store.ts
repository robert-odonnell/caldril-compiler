// The store: a write-ahead log and memtable in front of levels of sorted runs. A full
// memtable is flushed to level 0; a level that collects `fanout` runs is merged into one run
// of the next level.
import { Memtable } from "./memtable.ts";
import { SortedRun, mergeEntries } from "./run.ts";
import type { Entry, ReadStats, Slot } from "./run.ts";
import { WriteAheadLog, replay } from "./wal.ts";
import type { WalRecord } from "./wal.ts";

export class StoreError extends Error {
  readonly text: string;

  constructor(what: string, text: string) {
    super(`${what} '${text}' is empty or contains '|'`);
    this.name = "StoreError";
    this.text = text;
  }
}

export interface Options {
  readonly memtableLimit: number; // entries held in memory before a flush
  readonly fanout: number; // runs a level collects before they are merged into the next
  readonly blockSize: number; // entries per sparse-index block
  readonly bitsPerKey: number; // Bloom filter size
}

// What survives a crash: the runs, which never change once written, and the log's lines.
export interface Image {
  readonly levels: readonly (readonly SortedRun[])[];
  readonly log: readonly string[];
}

function slotOf(record: WalRecord): Slot {
  switch (record.kind) {
    case "put":
      return { kind: "value", value: record.value };
    case "delete":
      return { kind: "tombstone" };
    default: {
      const unreachable: never = record;
      return unreachable;
    }
  }
}

export class LsmStore {
  private readonly options: Options;
  private readonly memtable = new Memtable();
  private readonly log = new WriteAheadLog();
  private readonly levels: SortedRun[][] = [[]]; // within a level the newest run comes first
  private seq = 0;
  private nextRun = 1;
  readonly reads: ReadStats = { rangeSkips: 0, filterChecks: 0, filterNegatives: 0, falsePositives: 0, blocksRead: 0 };
  flushes = 0;
  compactions = 0;
  entriesDropped = 0;

  constructor(options: Options) {
    this.options = options;
  }

  // Rebuilds a store from what survived: adopts the runs and replays the log into a fresh
  // memtable. Returns the store, the records replayed and the damaged log lines given up.
  static recover(image: Image, options: Options): [LsmStore, number, number] {
    const store = new LsmStore(options);
    store.levels.length = 0;
    for (const runs of image.levels) {
      store.levels.push([...runs]);
      for (const run of runs) {
        store.nextRun = Math.max(store.nextRun, run.id + 1);
        for (const entry of run.entries) {
          store.seq = Math.max(store.seq, entry.seq);
        }
      }
    }
    const [records, givenUp] = replay(image.log);
    for (const record of records) {
      store.log.append(record);
      store.absorb(record);
      store.seq = Math.max(store.seq, record.seq);
    }
    return [store, records.length, givenUp];
  }

  put(key: string, value: string): void {
    this.check("key", key);
    this.check("value", value);
    this.write({ kind: "put", seq: ++this.seq, key, value });
  }

  delete(key: string): void {
    this.check("key", key);
    this.write({ kind: "delete", seq: ++this.seq, key });
  }

  // The newest entry for the key and where it was found: the memtable first, then each
  // level's runs from newest to oldest.
  find(key: string): [Entry | undefined, string] {
    const recent = this.memtable.get(key);
    if (recent !== undefined) {
      return [recent, "memtable"];
    }
    for (let level = 0; level < this.levels.length; level++) {
      for (const run of this.levels[level]) {
        const entry = run.lookup(key, this.reads);
        if (entry !== undefined) {
          return [entry, `L${level} #${run.id}`];
        }
      }
    }
    return [undefined, "none"];
  }

  get(key: string): string | undefined {
    const [entry] = this.find(key);
    return entry !== undefined && entry.slot.kind === "value" ? entry.slot.value : undefined;
  }

  // Live pairs with from <= key < to in key order, at most `limit` of them.
  scan(from: string, to: string, limit: number = Infinity): [string, string][] {
    const sources: Entry[][] = [this.memtable.range(from, to)];
    for (const runs of this.levels) {
      for (const run of runs) {
        sources.push(run.range(from, to));
      }
    }
    const pairs: [string, string][] = [];
    for (const entry of mergeEntries(sources, true)[0]) {
      if (pairs.length < limit && entry.slot.kind === "value") {
        pairs.push([entry.key, entry.slot.value]);
      }
    }
    return pairs;
  }

  // Writes the memtable out as the newest run of level 0 and empties the log.
  flush(): void {
    if (this.memtable.size === 0) {
      return;
    }
    this.levels[0].unshift(this.newRun(this.memtable.drain()));
    this.log.clear();
    this.flushes++;
    this.compact();
  }

  get memtableSize(): number {
    return this.memtable.size;
  }

  get logLength(): number {
    return this.log.length;
  }

  runCounts(): number[] {
    return this.levels.map((runs) => runs.length);
  }

  describeRuns(): string[] {
    const lines: string[] = [];
    this.levels.forEach((runs, level) => {
      for (const run of runs) {
        lines.push(`L${level} ${run.describe()}`);
      }
    });
    return lines;
  }

  image(): Image {
    return { levels: this.levels.map((runs) => [...runs]), log: this.log.contents() };
  }

  private check(what: string, text: string): void {
    if (text === "" || text.includes("|")) {
      throw new StoreError(what, text);
    }
  }

  // Log first, then memory: a change that reached the log is never lost.
  private write(record: WalRecord): void {
    this.log.append(record);
    this.absorb(record);
    if (this.memtable.size >= this.options.memtableLimit) {
      this.flush();
    }
  }

  private absorb(record: WalRecord): void {
    this.memtable.put({ key: record.key, seq: record.seq, slot: slotOf(record) });
  }

  private newRun(entries: readonly Entry[]): SortedRun {
    return new SortedRun(this.nextRun++, entries, this.options.blockSize, this.options.bitsPerKey);
  }

  // Merges every level that has collected `fanout` runs into one run of the level below it.
  // Tombstones are dropped only when no deeper level holds data they might still hide.
  private compact(): void {
    for (let level = 0; level < this.levels.length; level++) {
      const runs = this.levels[level];
      if (runs.length < this.options.fanout) {
        continue;
      }
      const bottom = this.levels.slice(level + 1).every((deeper) => deeper.length === 0);
      const [merged, dropped] = mergeEntries(runs.map((run) => run.entries), bottom);
      this.levels[level] = [];
      if (level + 1 === this.levels.length) {
        this.levels.push([]);
      }
      if (merged.length > 0) {
        this.levels[level + 1].unshift(this.newRun(merged));
      }
      this.entriesDropped += dropped;
      this.compactions++;
    }
  }
}
