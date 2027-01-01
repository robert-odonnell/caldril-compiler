import { CollectionError, EmptyCollectionError } from "./shared.ts";
import type { Show } from "./shared.ts";

/** A double-ended queue in a ring buffer that doubles when it is full. */
export class Deque<T> {
  private slots: (T | undefined)[] = [];
  private head = 0;
  private count = 0;

  constructor(capacity = 4) {
    if (!Number.isInteger(capacity) || capacity < 1) {
      throw new CollectionError("Deque", `cannot have a capacity of ${capacity}`);
    }
    for (let i = 0; i < capacity; i++) {
      this.slots.push(undefined);
    }
  }

  get size(): number {
    return this.count;
  }

  get capacity(): number {
    return this.slots.length;
  }

  /** The slot of the element `offset` places behind the front, wrapping round the end. */
  private slotOf(offset: number): number {
    return (this.head + offset) % this.slots.length;
  }

  /** Moves the elements, front first, to the start of a buffer twice the size. */
  private grow(): void {
    const larger: (T | undefined)[] = [];
    for (let offset = 0; offset < this.slots.length * 2; offset++) {
      larger.push(offset < this.count ? this.slots[this.slotOf(offset)] : undefined);
    }
    this.slots = larger;
    this.head = 0;
  }

  pushBack(item: T): void {
    if (this.count === this.slots.length) {
      this.grow();
    }
    this.slots[this.slotOf(this.count)] = item;
    this.count += 1;
  }

  pushFront(item: T): void {
    if (this.count === this.slots.length) {
      this.grow();
    }
    this.head = this.slotOf(this.slots.length - 1);
    this.slots[this.head] = item;
    this.count += 1;
  }

  private take(offset: number, operation: string): T {
    const item = this.count === 0 ? undefined : this.slots[this.slotOf(offset)];
    if (item === undefined) {
      throw new EmptyCollectionError("Deque", operation);
    }
    this.slots[this.slotOf(offset)] = undefined;
    this.count -= 1;
    return item;
  }

  popBack(): T {
    return this.take(this.count - 1, "popBack");
  }

  popFront(): T {
    const item = this.take(0, "popFront");
    this.head = this.slotOf(1);
    return item;
  }

  peekFront(): T | undefined {
    return this.count === 0 ? undefined : this.slots[this.head];
  }

  peekBack(): T | undefined {
    return this.count === 0 ? undefined : this.slots[this.slotOf(this.count - 1)];
  }

  toArray(): T[] {
    const items: T[] = [];
    for (let offset = 0; offset < this.count; offset++) {
      const item = this.slots[this.slotOf(offset)];
      if (item !== undefined) {
        items.push(item);
      }
    }
    return items;
  }

  /** The buffer as it lies in memory: a dot for a free slot, `>` before the front element. */
  layout(show: Show<T>): string {
    const cells = this.slots.map((item, slot) => {
      const text = item === undefined ? "." : show(item);
      return slot === this.head && this.count > 0 ? `>${text}` : text;
    });
    return `[${cells.join(" ")}]`;
  }
}
