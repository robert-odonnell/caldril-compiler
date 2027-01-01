// A growable list, for programs that share one generic class between files.
export class List<T> {
  private readonly items: T[] = [];

  length(): number {
    return this.items.length;
  }

  get(index: number): T {
    if (index < 0 || index >= this.items.length) {
      throw new RangeError(`no element ${index} in a list of ${this.items.length}`);
    }
    return this.items[index];
  }

  set(index: number, value: T): void {
    this.items[index] = value;
  }

  add(value: T): void {
    this.items.push(value);
  }

  contains(value: T): boolean {
    return this.items.includes(value);
  }
}
