/** Turns an element into text. The collections cannot print a `T` themselves, so errors use one. */
export type Show<T> = (value: T) => string;

export type Comparator<T> = (a: T, b: T) => number;

export const compareNumbers: Comparator<number> = (a, b) => a - b;

export const compareStrings: Comparator<string> = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

export class CollectionError extends Error {
  readonly collection: string;

  constructor(collection: string, message: string) {
    super(`${collection}: ${message}`);
    this.name = "CollectionError";
    this.collection = collection;
  }
}

/** A BiMap was asked to give one value to two keys. */
export class DuplicateValueError extends CollectionError {
  readonly value: string;
  readonly heldBy: string;

  constructor(key: string, value: string, heldBy: string) {
    super("BiMap", `cannot map ${key} to ${value}, which belongs to ${heldBy}`);
    this.name = "DuplicateValueError";
    this.value = value;
    this.heldBy = heldBy;
  }
}

export class EmptyCollectionError extends CollectionError {
  readonly operation: string;

  constructor(collection: string, operation: string) {
    super(collection, `${operation} on an empty collection`);
    this.name = "EmptyCollectionError";
    this.operation = operation;
  }
}

export class IndexOutOfRangeError extends CollectionError {
  readonly index: number;
  readonly size: number;

  constructor(collection: string, index: number, size: number) {
    super(collection, `index ${index} is outside 0..${size - 1}`);
    this.name = "IndexOutOfRangeError";
    this.index = index;
    this.size = size;
  }
}

/** A Counter was asked to take away more than it holds. */
export class CountUnderflowError extends CollectionError {
  readonly held: number;
  readonly asked: number;

  constructor(item: string, held: number, asked: number) {
    super("Counter", `cannot remove ${asked} of ${item}, only ${held} counted`);
    this.name = "CountUnderflowError";
    this.held = held;
    this.asked = asked;
  }
}

export function checkIndex(collection: string, index: number, size: number): void {
  if (!Number.isInteger(index) || index < 0 || index >= size) {
    throw new IndexOutOfRangeError(collection, index, size);
  }
}
