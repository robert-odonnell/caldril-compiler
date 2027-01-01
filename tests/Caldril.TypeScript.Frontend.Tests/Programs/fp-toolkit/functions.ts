/** Left to right: `pipe(f, g)(x)` is `g(f(x))`. */
export function pipe<A, B, C>(f: (a: A) => B, g: (b: B) => C): (a: A) => C;
export function pipe<A, B, C, D>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D): (a: A) => D;
export function pipe<A, B, C, D, E>(f: (a: A) => B, g: (b: B) => C, h: (c: C) => D, k: (d: D) => E): (a: A) => E;
export function pipe<A, B, C, D, E>(
  f: (a: A) => B,
  g: (b: B) => C,
  h?: (c: C) => D,
  k?: (d: D) => E,
): (a: A) => C | D | E {
  return (a) => {
    const c = g(f(a));
    if (h === undefined) {
      return c;
    }
    const d = h(c);
    return k === undefined ? d : k(d);
  };
}

/** Right to left, as mathematics writes it: `compose(f, g)(x)` is `f(g(x))`. */
export function compose<R, T1, T2>(f1: (x: T1) => R, f2: (x: T2) => T1): (x: T2) => R;
export function compose<R, T1, T2, T3>(f1: (x: T1) => R, f2: (x: T2) => T1, f3: (x: T3) => T2): (x: T3) => R;
export function compose<R, T1, T2, T3, T4>(
  f1: (x: T1) => R,
  f2: (x: T2) => T1,
  f3: (x: T3) => T2,
  f4: (x: T4) => T3,
): (x: T4) => R;
export function compose<R, T1, T2, T3, T4>(
  f1: (x: T1) => R,
  f2: (x: T2) => T1,
  f3?: (x: T3) => T2,
  f4?: (x: T4) => T3,
): (x: T2 & T3 & T4) => R {
  // The argument goes to whichever function was given last, so it has to suit each of them.
  return (x) => {
    if (f3 === undefined) {
      return f1(f2(x));
    }
    return f1(f2(f3(f4 === undefined ? x : f4(x))));
  };
}

export function curry2<A, B, R>(fn: (a: A, b: B) => R): (a: A) => (b: B) => R {
  return (a) => (b) => fn(a, b);
}

export function curry3<A, B, C, R>(fn: (a: A, b: B, c: C) => R): (a: A) => (b: B) => (c: C) => R {
  return (a) => (b) => (c) => fn(a, b, c);
}

export function identity<T>(value: T): T {
  return value;
}

/** A function of one argument that remembers its results and counts how often that helped. */
export class Memo<K, V> {
  private readonly cache = new Map<K, V>();
  private readonly compute: (key: K) => V;
  private hitCount = 0;
  private missCount = 0;

  constructor(compute: (key: K) => V) {
    this.compute = compute;
  }

  get hits(): number {
    return this.hitCount;
  }

  get misses(): number {
    return this.missCount;
  }

  get(key: K): V {
    const cached = this.cache.get(key);
    if (cached !== undefined) {
      this.hitCount += 1;
      return cached;
    }
    this.missCount += 1;
    const value = this.compute(key);
    this.cache.set(key, value);
    return value;
  }
}

export function memoize<K, V>(compute: (key: K) => V): Memo<K, V> {
  return new Memo(compute);
}

type LazyState<T> = { readonly kind: "pending"; readonly thunk: () => T } | { readonly kind: "ready"; readonly value: T };

/** A value computed the first time it is asked for, and never again. */
export class Lazy<T> {
  private state: LazyState<T>;

  constructor(thunk: () => T) {
    this.state = { kind: "pending", thunk };
  }

  get evaluated(): boolean {
    return this.state.kind === "ready";
  }

  get value(): T {
    if (this.state.kind === "pending") {
      this.state = { kind: "ready", value: this.state.thunk() };
    }
    return this.state.value;
  }

  /** A new lazy value on top of this one: nothing runs until it is read. */
  map<U>(fn: (value: T) => U): Lazy<U> {
    return new Lazy(() => fn(this.value));
  }
}
