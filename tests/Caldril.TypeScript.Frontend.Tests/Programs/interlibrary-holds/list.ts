class ListNode<T> {
  next: ListNode<T> | null = null;
  public value: T;

  constructor(value: T) {
    this.value = value;
  }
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
  forEach(visit: (value: T, index: number) => void): void {
    let index = 0;
    for (let node = this.head; node !== null; node = node.next) {
      visit(node.value, index++);
    }
  }

  toArray(): T[] {
    const items: T[] = [];
    this.forEach((value) => items.push(value));
    return items;
  }
}
