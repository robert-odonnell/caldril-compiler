// A binary min-heap ordered by a comparison function. Ties are broken by insertion
// order, so the search is deterministic.
export class MinHeap<T> {
  private readonly items: { value: T; order: number }[] = [];
  private readonly compare: (a: T, b: T) => number;
  private inserted = 0;

  constructor(compare: (a: T, b: T) => number) {
    this.compare = compare;
  }

  get size(): number {
    return this.items.length;
  }

  push(value: T): void {
    this.items.push({ value, order: this.inserted++ });
    this.siftUp(this.items.length - 1);
  }

  pop(): T | undefined {
    if (this.items.length === 0) {
      return undefined;
    }
    const top = this.items[0];
    const last = this.items[this.items.length - 1];
    this.items.length = this.items.length - 1;
    if (this.items.length > 0) {
      this.items[0] = last;
      this.siftDown(0);
    }
    return top.value;
  }

  private entry(index: number): { value: T; order: number } {
    const item = this.items.at(index);
    if (index < 0 || item === undefined) throw new RangeError("missing heap entry");
    return item;
  }

  private before(i: number, j: number): boolean {
    const a = this.entry(i);
    const b = this.entry(j);
    const order = this.compare(a.value, b.value);
    return order < 0 || (order === 0 && a.order < b.order);
  }

  private swap(i: number, j: number): void {
    const a = this.entry(i);
    const b = this.entry(j);
    const value = a.value;
    const order = a.order;
    a.value = b.value;
    a.order = b.order;
    b.value = value;
    b.order = order;
  }

  private siftUp(start: number): void {
    let child = start;
    while (child > 0) {
      const parent = (child - 1) >> 1;
      if (!this.before(child, parent)) {
        break;
      }
      this.swap(child, parent);
      child = parent;
    }
  }

  private siftDown(start: number): void {
    let parent = start;
    for (;;) {
      const left = parent * 2 + 1;
      const right = left + 1;
      let smallest = parent;
      if (left < this.items.length && this.before(left, smallest)) {
        smallest = left;
      }
      if (right < this.items.length && this.before(right, smallest)) {
        smallest = right;
      }
      if (smallest === parent) {
        break;
      }
      this.swap(parent, smallest);
      parent = smallest;
    }
  }
}
