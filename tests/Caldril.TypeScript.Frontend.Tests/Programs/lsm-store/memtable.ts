// The memtable: recent writes held sorted by key, so a flush is a plain copy.
import { lowerBound } from "./run.ts";
import type { Entry } from "./run.ts";

const keyOf = (entry: Entry): string => entry.key;

export class Memtable {
  private entries: Entry[] = [];

  get size(): number {
    return this.entries.length;
  }

  put(entry: Entry): void {
    const at = lowerBound(this.entries, entry.key, keyOf);
    if (at < this.entries.length && this.entries[at].key === entry.key) {
      this.entries[at] = entry;
    } else {
      this.entries.splice(at, 0, entry);
    }
  }

  get(key: string): Entry | undefined {
    const at = lowerBound(this.entries, key, keyOf);
    return at < this.entries.length && this.entries[at].key === key ? this.entries[at] : undefined;
  }

  range(from: string, to: string): Entry[] {
    return this.entries.slice(lowerBound(this.entries, from, keyOf), lowerBound(this.entries, to, keyOf));
  }

  // Hands over the sorted entries and starts empty again.
  drain(): Entry[] {
    const drained = this.entries;
    this.entries = [];
    return drained;
  }
}
