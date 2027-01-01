export interface Problem { readonly name: string; readonly message: string }
export type Ok<T> = { readonly ok: true; readonly value: T };
export type Err<E> = { readonly ok: false; readonly error: E };
export type Result<T, E = Problem> = Ok<T> | Err<E>;

export type Some<T> = { readonly some: true; readonly value: T };
export type None = { readonly some: false };
export type Option<T> = Some<T> | None;

export const ok = <T>(value: T): Ok<T> => ({ ok: true, value });
export const err = <E>(error: E): Err<E> => ({ ok: false, error });
export const some = <T>(value: T): Some<T> => ({ some: true, value });
export const none: None = { some: false };

export class UnwrapError extends Error {
  constructor(message: string, readonly detail: unknown) {
    super(message);
    this.name = "UnwrapError";
  }
}

export function isOk<T, E>(result: Result<T, E>): result is Ok<T> {
  return result.ok;
}

export function isErr<T, E>(result: Result<T, E>): result is Err<E> {
  return !result.ok;
}

export function map<T, U, E>(result: Result<T, E>, f: (value: T) => U): Result<U, E> {
  return result.ok ? ok(f(result.value)) : result;
}

export function mapErr<T, E, F>(result: Result<T, E>, f: (error: E) => F): Result<T, F> {
  return result.ok ? result : err(f(result.error));
}

export function andThen<T, U, E, F>(result: Result<T, E>, f: (value: T) => Result<U, F>): Result<U, E | F> {
  return result.ok ? f(result.value) : result;
}

export function orElse<T, E, F>(result: Result<T, E>, f: (error: E) => Result<T, F>): Result<T, F> {
  return result.ok ? result : f(result.error);
}

export function unwrapOr<T, E>(result: Result<T, E>, fallback: T): T {
  return result.ok ? result.value : fallback;
}

export function unwrap<T, E>(result: Result<T, E>): T {
  if (result.ok) return result.value;
  throw new UnwrapError("Called unwrap on an error", result.error);
}

export function match<T, E, A, B = A>(result: Result<T, E>, arms: { ok: (value: T) => A; err: (error: E) => B }): A | B {
  return result.ok ? arms.ok(result.value) : arms.err(result.error);
}

/** The values of all the results, or the first error. */
export function all<T, E>(results: readonly Result<T, E>[]): Result<T[], E> {
  const values: T[] = [];
  for (const result of results) {
    if (!result.ok) return result;
    values.push(result.value);
  }
  return ok(values);
}

/** The values of two results of different types, or the first error. */
export function both<A, B, E>(a: Result<A, E>, b: Result<B, E>): Result<[A, B], E> {
  return andThen(a, (left) => map(b, (right): [A, B] => [left, right]));
}

export function partition<T, E>(results: Iterable<Result<T, E>>): [values: T[], errors: E[]] {
  const values: T[] = [];
  const errors: E[] = [];
  for (const result of results) {
    if (isOk(result)) values.push(result.value);
    else errors.push(result.error);
  }
  return [values, errors];
}

export function attempt<T>(f: () => T): Result<T> {
  try {
    return ok(f());
  } catch (e) {
    return err(e instanceof Error ? e : new Error(String(e)));
  }
}

export async function fromPromise<T>(promise: Promise<T>): Promise<Result<T>> {
  try {
    return ok(await promise);
  } catch (e) {
    return err(e instanceof Error ? e : new Error(String(e)));
  }
}

/** The operations on an option, under one name. */
export const Option = {
  from: <T>(value: T | null | undefined): Option<T> => (value == null ? none : some(value)),
  map: <T, U>(option: Option<T>, f: (value: T) => U): Option<U> => (option.some ? some(f(option.value)) : none),
  andThen: <T, U>(option: Option<T>, f: (value: T) => Option<U>): Option<U> => (option.some ? f(option.value) : none),
  filter: <T>(option: Option<T>, keep: (value: T) => boolean): Option<T> => (option.some && keep(option.value) ? option : none),
  unwrapOr: <T>(option: Option<T>, fallback: T): T => (option.some ? option.value : fallback),
  okOr: <T, E>(option: Option<T>, error: E): Result<T, E> => (option.some ? ok(option.value) : err(error)),
  *values<T>(options: Iterable<Option<T>>): Generator<T> {
    for (const option of options) if (option.some) yield option.value;
  },
} as const;
