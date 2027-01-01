export type Maybe<T> = { readonly kind: "some"; readonly value: T } | { readonly kind: "none" };

export function some<T>(value: T): Maybe<T> {
  return { kind: "some", value };
}

export function none<T>(): Maybe<T> {
  return { kind: "none" };
}

export function fromOptional<T>(value: T | undefined): Maybe<T> {
  return value === undefined ? none() : some(value);
}

export function foldMaybe<T, R>(maybe: Maybe<T>, onNone: () => R, onSome: (value: T) => R): R {
  switch (maybe.kind) {
    case "some":
      return onSome(maybe.value);
    case "none":
      return onNone();
    default: {
      const unreachable: never = maybe;
      return unreachable;
    }
  }
}

export function mapMaybe<T, U>(maybe: Maybe<T>, fn: (value: T) => U): Maybe<U> {
  return maybe.kind === "some" ? some(fn(maybe.value)) : none();
}

export function flatMapMaybe<T, U>(maybe: Maybe<T>, fn: (value: T) => Maybe<U>): Maybe<U> {
  return maybe.kind === "some" ? fn(maybe.value) : none();
}

export function getMaybeOrElse<T>(maybe: Maybe<T>, fallback: T): T {
  return maybe.kind === "some" ? maybe.value : fallback;
}

/** By convention the left side carries the failure and the right side the result. */
export type Either<L, R> = { readonly kind: "left"; readonly error: L } | { readonly kind: "right"; readonly value: R };

export function left<L, R>(error: L): Either<L, R> {
  return { kind: "left", error };
}

export function right<L, R>(value: R): Either<L, R> {
  return { kind: "right", value };
}

export function foldEither<L, R, T>(either: Either<L, R>, onLeft: (error: L) => T, onRight: (value: R) => T): T {
  switch (either.kind) {
    case "left":
      return onLeft(either.error);
    case "right":
      return onRight(either.value);
    default: {
      const unreachable: never = either;
      return unreachable;
    }
  }
}

export function mapEither<L, R, T>(either: Either<L, R>, fn: (value: R) => T): Either<L, T> {
  return either.kind === "right" ? right(fn(either.value)) : left(either.error);
}

/** Runs the next step only on success: the first failure is the one that comes out. */
export function flatMapEither<L, R, T>(either: Either<L, R>, fn: (value: R) => Either<L, T>): Either<L, T> {
  return either.kind === "right" ? fn(either.value) : left(either.error);
}

export function getEitherOrElse<L, R>(either: Either<L, R>, fallback: R): R {
  return either.kind === "right" ? either.value : fallback;
}

/** Separates failures from results, each side in input order. */
export function separate<L, R>(eithers: readonly Either<L, R>[]): [L[], R[]] {
  const errors: L[] = [];
  const values: R[] = [];
  for (const either of eithers) {
    if (either.kind === "left") {
      errors.push(either.error);
    } else {
      values.push(either.value);
    }
  }
  return [errors, values];
}
