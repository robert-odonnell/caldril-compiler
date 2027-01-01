export class EmptyError extends Error {
  readonly operation: string;

  constructor(operation: string) {
    super(`nothing to ${operation}`);
    this.name = "EmptyError";
    this.operation = operation;
  }
}

interface Cell<T> {
  readonly head: T;
  readonly tail: Cell<T> | undefined;
}

/** An immutable stack: pushing and popping answer new stacks that share their cells. */
export class PStack<T> {
  readonly size: number;
  private readonly top: Cell<T> | undefined;

  private constructor(top: Cell<T> | undefined, size: number) {
    this.top = top;
    this.size = size;
  }

  static empty<T>(): PStack<T> {
    return new PStack<T>(undefined, 0);
  }

  static of<T>(...items: T[]): PStack<T> {
    return items.reduce((stack, item) => stack.push(item), PStack.empty<T>());
  }

  get isEmpty(): boolean {
    return this.top === undefined;
  }

  push(value: T): PStack<T> {
    return new PStack<T>({ head: value, tail: this.top }, this.size + 1);
  }

  peek(operation = "peek"): T {
    if (this.top === undefined) throw new EmptyError(operation);
    return this.top.head;
  }

  pop(operation = "pop"): PStack<T> {
    if (this.top === undefined) throw new EmptyError(operation);
    return new PStack<T>(this.top.tail, this.size - 1);
  }

  /** The items from the top down. */
  toArray(): T[] {
    const items: T[] = [];
    for (let cell = this.top; cell !== undefined; cell = cell.tail) items.push(cell.head);
    return items;
  }
}

/** An undo history over immutable states: the past and the future are persistent stacks. */
export class History<S> {
  readonly present: S;
  private readonly past: PStack<S>;
  private readonly future: PStack<S>;

  private constructor(present: S, past: PStack<S>, future: PStack<S>) {
    this.present = present;
    this.past = past;
    this.future = future;
  }

  static startingAt<S>(state: S): History<S> {
    return new History<S>(state, PStack.empty<S>(), PStack.empty<S>());
  }

  get undoable(): number {
    return this.past.size;
  }

  get redoable(): number {
    return this.future.size;
  }

  /** Records a new state; whatever had been undone can no longer be redone. */
  commit(next: S): History<S> {
    return new History<S>(next, this.past.push(this.present), PStack.empty<S>());
  }

  undo(): History<S> {
    return new History<S>(this.past.peek("undo"), this.past.pop("undo"), this.future.push(this.present));
  }

  redo(): History<S> {
    return new History<S>(this.future.peek("redo"), this.past.push(this.present), this.future.pop("redo"));
  }
}
