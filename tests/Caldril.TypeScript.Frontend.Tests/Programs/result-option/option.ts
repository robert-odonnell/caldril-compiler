export type Option<T> = { readonly some: true; readonly value: T } | { readonly some: false };

export const none: Option<never> = { some: false };

export function some<T>(value: T): Option<T> {
  return { some: true, value };
}

export function fromNullable<T>(value: T | null | undefined): Option<T> {
  return value === null || value === undefined ? none : some(value);
}

export function map<T, U>(option: Option<T>, transform: (value: T) => U): Option<U> {
  return option.some ? some(transform(option.value)) : none;
}

export function flatMap<T, U>(option: Option<T>, transform: (value: T) => Option<U>): Option<U> {
  return option.some ? transform(option.value) : none;
}

export function filter<T>(option: Option<T>, keep: (value: T) => boolean): Option<T> {
  return option.some && keep(option.value) ? option : none;
}

export function getOr<T>(option: Option<T>, fallback: T): T {
  return option.some ? option.value : fallback;
}

export function getOrElse<T>(option: Option<T>, fallback: () => T): T {
  return option.some ? option.value : fallback();
}

export function orElse<T>(option: Option<T>, alternative: () => Option<T>): Option<T> {
  return option.some ? option : alternative();
}

export function zip<A, B>(a: Option<A>, b: Option<B>): Option<[A, B]> {
  return a.some && b.some ? some<[A, B]>([a.value, b.value]) : none;
}

export function match<T, U>(option: Option<T>, cases: { some: (value: T) => U; none: () => U }): U {
  return option.some ? cases.some(option.value) : cases.none();
}

// Every value, or none if any is missing.
export function all<T>(options: readonly Option<T>[]): Option<T[]> {
  const values: T[] = [];
  for (const option of options) {
    if (!option.some) {
      return none;
    }
    values.push(option.value);
  }
  return some(values);
}

// The values that are present.
export function compact<T>(options: readonly Option<T>[]): T[] {
  const values: T[] = [];
  for (const option of options) {
    if (option.some) {
      values.push(option.value);
    }
  }
  return values;
}

export function first<T>(items: readonly T[], test: (item: T) => boolean): Option<T> {
  for (const item of items) {
    if (test(item)) {
      return some(item);
    }
  }
  return none;
}

export function lookup<K, V>(map: ReadonlyMap<K, V>, key: K): Option<V> {
  return map.has(key) ? fromNullable(map.get(key)) : none;
}

export function show<T>(option: Option<T>, render: (value: T) => string): string {
  return option.some ? "some(" + render(option.value) + ")" : "none";
}
