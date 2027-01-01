import type { Option } from "./option.ts";
import { none, some } from "./option.ts";

export type Result<T, E> = { readonly ok: true; readonly value: T } | { readonly ok: false; readonly error: E };

export function ok<T>(value: T): Result<T, never> {
  return { ok: true, value };
}

export function err<E>(error: E): Result<never, E> {
  return { ok: false, error };
}

export function map<T, U, E>(result: Result<T, E>, transform: (value: T) => U): Result<U, E> {
  return result.ok ? ok(transform(result.value)) : result;
}

export function mapError<T, E, F>(result: Result<T, E>, transform: (error: E) => F): Result<T, F> {
  return result.ok ? result : err(transform(result.error));
}

export function andThen<T, U, E>(result: Result<T, E>, next: (value: T) => Result<U, E>): Result<U, E> {
  return result.ok ? next(result.value) : result;
}

export function orElse<T, E, F>(result: Result<T, E>, recover: (error: E) => Result<T, F>): Result<T, F> {
  return result.ok ? result : recover(result.error);
}

export function unwrapOr<T, E>(result: Result<T, E>, fallback: T): T {
  return result.ok ? result.value : fallback;
}

export function match<T, E, U>(result: Result<T, E>, cases: { ok: (value: T) => U; err: (error: E) => U }): U {
  return result.ok ? cases.ok(result.value) : cases.err(result.error);
}

export function toOption<T, E>(result: Result<T, E>): Option<T> {
  return result.ok ? some(result.value) : none;
}

export function fromOption<T, E>(option: Option<T>, error: () => E): Result<T, E> {
  return option.some ? ok(option.value) : err(error());
}

// The first error stops the collection.
export function collect<T, E>(results: readonly Result<T, E>[]): Result<T[], E> {
  const values: T[] = [];
  for (const result of results) {
    if (!result.ok) {
      return result;
    }
    values.push(result.value);
  }
  return ok(values);
}

// Every error is kept: the values if there were none, all the errors otherwise.
export function validateAll<T, E>(results: readonly Result<T, E>[]): Result<T[], E[]> {
  const values: T[] = [];
  const errors: E[] = [];
  for (const result of results) {
    if (result.ok) {
      values.push(result.value);
    } else {
      errors.push(result.error);
    }
  }
  return errors.length === 0 ? ok(values) : err(errors);
}

export function partition<T, E>(results: readonly Result<T, E>[]): { values: T[]; errors: E[] } {
  const values: T[] = [];
  const errors: E[] = [];
  for (const result of results) {
    if (result.ok) {
      values.push(result.value);
    } else {
      errors.push(result.error);
    }
  }
  return { values, errors };
}

// Runs code that may throw and captures the failure as a value.
export function attempt<T>(action: () => T): Result<T, string> {
  try {
    return ok(action());
  } catch (error) {
    return err(error instanceof Error ? error.message : "unknown error");
  }
}

export function combine<A, B, E>(a: Result<A, E>, b: Result<B, E>): Result<[A, B], E> {
  if (!a.ok) {
    return a;
  }
  if (!b.ok) {
    return b;
  }
  return ok<[A, B]>([a.value, b.value]);
}
