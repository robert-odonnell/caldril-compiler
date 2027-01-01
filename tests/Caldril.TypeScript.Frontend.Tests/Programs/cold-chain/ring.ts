export class Ring<T> {
  private slots: T[] = [];
  private head = 0;
  readonly capacity: number;

  constructor(capacity: number) {
    if (!Number.isInteger(capacity) || capacity < 1) {
      throw new Error("capacity must be a positive integer");
    }
    this.capacity = capacity;
  }

  push(value: T): T | undefined {
    if (this.slots.length < this.capacity) {
      this.slots.push(value);
      return undefined;
    }
    const evicted = this.slots.splice(this.head, 1, value).at(0);
    this.head = (this.head + 1) % this.capacity;
    return evicted;
  }

  recent(): T[] {
    return [...this.slots.slice(this.head), ...this.slots.slice(0, this.head)];
  }

  clear(): void {
    this.slots.length = 0;
    this.head = 0;
  }
}
