class ListNode<T> {
  next: ListNode<T> | null = null;
  constructor(public value: T) {}
}

export class LinkedList<T> {
  private head: ListNode<T> | null = null;
  private tail: ListNode<T> | null = null;
  private count = 0;

  static from<T>(items: T[]): LinkedList<T> {
    const list = new LinkedList<T>();
    for (const item of items) {
      list.append(item);
    }
    return list;
  }

  get size(): number {
    return this.count;
  }

  isEmpty(): boolean {
    return this.count === 0;
  }

  append(value: T): void {
    const node = new ListNode(value);
    if (this.tail === null) {
      this.head = node;
      this.tail = node;
    } else {
      this.tail.next = node;
      this.tail = node;
    }
    this.count++;
  }

  prepend(value: T): void {
    const node = new ListNode(value);
    node.next = this.head;
    this.head = node;
    if (this.tail === null) {
      this.tail = node;
    }
    this.count++;
  }

  removeFirst(): T | undefined {
    const node = this.head;
    if (node === null) {
      return undefined;
    }
    this.head = node.next;
    if (this.head === null) {
      this.tail = null;
    }
    this.count--;
    return node.value;
  }

  get(index: number): T | undefined {
    let node = this.head;
    let i = 0;
    while (node !== null && i < index) {
      node = node.next;
      i++;
    }
    return node?.value;
  }

  find(predicate: (value: T) => boolean): T | undefined {
    for (let node = this.head; node !== null; node = node.next) {
      if (predicate(node.value)) {
        return node.value;
      }
    }
    return undefined;
  }

  indexOf(value: T): number {
    let index = 0;
    for (let node = this.head; node !== null; node = node.next) {
      if (node.value === value) {
        return index;
      }
      index++;
    }
    return -1;
  }

  remove(predicate: (value: T) => boolean): number {
    let removed = 0;
    while (this.head !== null && predicate(this.head.value)) {
      this.head = this.head.next;
      removed++;
    }
    let node = this.head;
    while (node !== null && node.next !== null) {
      if (predicate(node.next.value)) {
        node.next = node.next.next;
        removed++;
      } else {
        node = node.next;
      }
    }
    this.tail = node;
    this.count -= removed;
    return removed;
  }

  reverse(): void {
    let previous: ListNode<T> | null = null;
    let node = this.head;
    this.tail = node;
    while (node !== null) {
      const next = node.next;
      node.next = previous;
      previous = node;
      node = next;
    }
    this.head = previous;
  }

  forEach(visit: (value: T, index: number) => void): void {
    let index = 0;
    for (let node = this.head; node !== null; node = node.next) {
      visit(node.value, index++);
    }
  }

  map<U>(transform: (value: T) => U): LinkedList<U> {
    const result = new LinkedList<U>();
    this.forEach((value) => result.append(transform(value)));
    return result;
  }

  filter(predicate: (value: T) => boolean): LinkedList<T> {
    const result = new LinkedList<T>();
    this.forEach((value) => {
      if (predicate(value)) {
        result.append(value);
      }
    });
    return result;
  }

  reduce<U>(combine: (acc: U, value: T) => U, initial: U): U {
    let acc = initial;
    this.forEach((value) => {
      acc = combine(acc, value);
    });
    return acc;
  }

  toArray(): T[] {
    const items: T[] = [];
    this.forEach((value) => items.push(value));
    return items;
  }

  toString(): string {
    return this.isEmpty() ? "(empty)" : this.toArray().join(" -> ");
  }
}
