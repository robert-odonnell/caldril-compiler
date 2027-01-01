export class Heap<T> {
  private entries: T[] = [];
  private before: (a: T, b: T) => boolean;

  constructor(before: (a: T, b: T) => boolean) {
    this.before = before;
  }

  get size(): number {
    return this.entries.length;
  }

  put(item: T): void {
    let hole = this.entries.length;
    this.entries.push(item);
    while (hole > 0) {
      const parent = Math.floor((hole - 1) / 2);
      if (!this.before(item, this.entries[parent])) break;
      this.entries[hole] = this.entries[parent];
      hole = parent;
    }
    this.entries[hole] = item;
  }

  take(): T | undefined {
    if (this.size === 0) return undefined;
    const first = this.entries[0];
    const last = this.entries.pop()!;
    if (this.size === 0) return first;

    let hole = 0;
    while (2 * hole + 1 < this.size) {
      let child = 2 * hole + 1;
      const right = child + 1;
      if (
        right < this.size &&
        this.before(this.entries[right], this.entries[child])
      ) {
        child = right;
      }
      if (!this.before(this.entries[child], last)) break;
      this.entries[hole] = this.entries[child];
      hole = child;
    }
    this.entries[hole] = last;
    return first;
  }
}
