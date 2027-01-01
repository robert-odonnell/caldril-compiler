import type { Job, Observer, Runtime, Source } from "./runtime.ts";

export type Equals<T> = (a: T, b: T) => boolean;

/** A writable value. Setting it to an equal value changes nothing and notifies nobody. */
export class Signal<T> implements Source {
  readonly name: string;
  private readonly runtime: Runtime;
  private readonly equals: Equals<T>;
  private readonly observers = new Set<Observer>();
  private value: T;
  private changes = 0;

  constructor(runtime: Runtime, name: string, initial: T, equals?: Equals<T>) {
    this.runtime = runtime;
    this.name = name;
    this.value = initial;
    this.equals = equals ?? ((a, b) => a === b);
  }

  version(): number {
    return this.changes;
  }

  get(): T {
    this.runtime.track(this);
    return this.value;
  }

  /** Reads the value without becoming a dependency of whoever is running. */
  peek(): T {
    return this.value;
  }

  set(next: T): void {
    if (this.equals(this.value, next)) {
      return;
    }
    this.value = next;
    this.changes++;
    for (const observer of this.observers) {
      observer.invalidate();
    }
    this.runtime.flush();
  }

  update(change: (current: T) => T): void {
    this.set(change(this.value));
  }

  refresh(): void {}

  subscribe(observer: Observer): void {
    this.observers.add(observer);
  }

  unsubscribe(observer: Observer): void {
    this.observers.delete(observer);
  }
}

/** The bookkeeping shared by computed values and effects: which sources the last run read. */
abstract class Tracker implements Observer {
  readonly name: string;
  protected readonly runtime: Runtime;
  /** Each source read by the last run, with the version it had then. */
  private readonly seen = new Map<Source, number>();

  constructor(runtime: Runtime, name: string) {
    this.runtime = runtime;
    this.name = name;
  }

  abstract invalidate(): void;

  depend(source: Source): void {
    if (!this.seen.has(source)) {
      this.seen.set(source, source.version());
      source.subscribe(this);
    }
  }

  /** Whether any source read by the last run has a new value; brings the sources up to date first. */
  protected sourcesChanged(): boolean {
    for (const [source, version] of this.seen) {
      source.refresh();
      if (source.version() !== version) {
        return true;
      }
    }
    return false;
  }

  /** Forgets the sources of the last run, so that the next run subscribes to what it reads. */
  protected release(): void {
    for (const source of this.seen.keys()) {
      source.unsubscribe(this);
    }
    this.seen.clear();
  }

  get sources(): string[] {
    return [...this.seen.keys()].map((source) => source.name);
  }
}

/** A derived value, computed when first read and again only after a source really changed. */
export class Computed<T> extends Tracker implements Source {
  private readonly compute: () => T;
  private readonly equals: Equals<T>;
  private readonly observers = new Set<Observer>();
  private cache: { readonly value: T } | undefined = undefined;
  private stale = true;
  private busy = false;
  private changes = 0;

  constructor(runtime: Runtime, name: string, compute: () => T, equals?: Equals<T>) {
    super(runtime, name);
    this.compute = compute;
    this.equals = equals ?? ((a, b) => a === b);
  }

  version(): number {
    return this.changes;
  }

  get(): T {
    const current = this.current();
    this.runtime.track(this);
    return current.value;
  }

  refresh(): void {
    this.current();
  }

  invalidate(): void {
    if (this.stale) {
      return;
    }
    this.stale = true;
    for (const observer of this.observers) {
      observer.invalidate();
    }
  }

  subscribe(observer: Observer): void {
    this.observers.add(observer);
  }

  unsubscribe(observer: Observer): void {
    this.observers.delete(observer);
  }

  private current(): { readonly value: T } {
    if (this.busy) {
      throw this.runtime.cycleThrough(this.name);
    }
    const cache = this.cache;
    if (cache !== undefined && !this.stale) {
      return cache;
    }
    this.busy = true;
    try {
      return this.runtime.evaluate(this.name, () => {
        if (cache !== undefined && !this.sourcesChanged()) {
          this.stale = false;
          return cache;
        }
        return this.recompute(cache);
      });
    } finally {
      this.busy = false;
    }
  }

  private recompute(previous: { readonly value: T } | undefined): { readonly value: T } {
    this.release();
    // Without a cache, a run that throws is simply tried again by the next read.
    this.cache = undefined;
    const value = this.runtime.observe(this, this.compute);
    this.stale = false;
    if (previous !== undefined && this.equals(previous.value, value)) {
      // An equal result keeps its version, so nothing downstream runs again.
      this.cache = previous;
      return previous;
    }
    const next = { value };
    this.cache = next;
    this.changes++;
    return next;
  }
}

/** A side effect that runs once at once, then again whenever something it read has changed. */
export class Effect extends Tracker implements Job {
  private readonly body: () => void;
  private stale = false;
  private disposed = false;

  constructor(runtime: Runtime, name: string, body: () => void) {
    super(runtime, name);
    this.body = body;
    this.execute();
  }

  get isDisposed(): boolean {
    return this.disposed;
  }

  invalidate(): void {
    if (this.stale || this.disposed) {
      return;
    }
    this.stale = true;
    this.runtime.schedule(this);
  }

  run(): void {
    if (this.disposed || !this.stale) {
      return;
    }
    this.stale = false;
    if (this.sourcesChanged()) {
      this.execute();
    }
  }

  dispose(): void {
    this.disposed = true;
    this.release();
  }

  private execute(): void {
    this.release();
    this.runtime.observe(this, () => { this.body(); return true; });
  }
}
