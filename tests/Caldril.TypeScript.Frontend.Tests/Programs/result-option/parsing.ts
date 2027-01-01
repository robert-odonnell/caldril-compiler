import * as O from "./option.ts";
import type { Option } from "./option.ts";
import * as R from "./result.ts";
import type { Result } from "./result.ts";

export type FieldError =
  | { readonly kind: "missing"; readonly field: string }
  | { readonly kind: "not-a-number"; readonly field: string; readonly text: string }
  | { readonly kind: "out-of-range"; readonly field: string; readonly value: number; readonly min: number; readonly max: number }
  | { readonly kind: "bad-format"; readonly field: string; readonly expected: string };

export function describe(error: FieldError): string {
  switch (error.kind) {
    case "missing":
      return error.field + " is required";
    case "not-a-number":
      return error.field + " '" + error.text + "' is not a number";
    case "out-of-range":
      return error.field + " " + String(error.value) + " is outside " + String(error.min) + ".." + String(error.max);
    case "bad-format":
      return error.field + " should be " + error.expected;
  }
}

export type Form = ReadonlyMap<string, string>;

export function parseForm(text: string): Form {
  const form = new Map<string, string>();
  for (const pair of text.split("&")) {
    const at = pair.indexOf("=");
    if (at > 0) {
      form.set(pair.slice(0, at), pair.slice(at + 1));
    }
  }
  return form;
}

export function field(form: Form, name: string): Option<string> {
  return O.filter(O.lookup(form, name), (value) => value.trim() !== "");
}

export function required(form: Form, name: string): Result<string, FieldError> {
  return R.fromOption(field(form, name), (): FieldError => ({ kind: "missing", field: name }));
}

export function integer(name: string, text: string): Result<number, FieldError> {
  const value = Number(text);
  return Number.isInteger(value) ? R.ok(value) : R.err({ kind: "not-a-number", field: name, text });
}

export function between(name: string, min: number, max: number): (value: number) => Result<number, FieldError> {
  return (value) => (value >= min && value <= max ? R.ok(value) : R.err({ kind: "out-of-range", field: name, value, min, max }));
}

export function email(name: string, text: string): Result<string, FieldError> {
  const at = text.indexOf("@");
  const valid = at > 0 && at === text.lastIndexOf("@") && text.indexOf(".", at) > at + 1 && !text.endsWith(".");
  return valid ? R.ok(text.toLowerCase()) : R.err({ kind: "bad-format", field: name, expected: "an email address" });
}

export interface Booking {
  readonly name: string;
  readonly email: string;
  readonly guests: number;
  readonly nights: number;
  readonly note: Option<string>;
}

// Stops at the first invalid field.
export function parseBooking(form: Form): Result<Booking, FieldError> {
  return R.andThen(required(form, "name"), (name) =>
    R.andThen(R.andThen(required(form, "email"), (text) => email("email", text)), (address) =>
      R.andThen(R.andThen(R.andThen(required(form, "guests"), (text) => integer("guests", text)), between("guests", 1, 8)), (guests) =>
        R.map(R.andThen(R.andThen(required(form, "nights"), (text) => integer("nights", text)), between("nights", 1, 30)), (nights) => ({
          name,
          email: address,
          guests,
          nights,
          note: field(form, "note"),
        })),
      ),
    ),
  );
}

// Reports every invalid field.
export function validateBooking(form: Form): Result<Booking, FieldError[]> {
  const name = required(form, "name");
  const address = R.andThen(required(form, "email"), (text) => email("email", text));
  const guests = R.andThen(R.andThen(required(form, "guests"), (text) => integer("guests", text)), between("guests", 1, 8));
  const nights = R.andThen(R.andThen(required(form, "nights"), (text) => integer("nights", text)), between("nights", 1, 30));
  if (name.ok && address.ok && guests.ok && nights.ok) {
    return R.ok({ name: name.value, email: address.value, guests: guests.value, nights: nights.value, note: field(form, "note") });
  }
  const errors: FieldError[] = [];
  for (const result of [name, address, guests, nights]) {
    if (!result.ok) {
      errors.push(result.error);
    }
  }
  return R.err(errors);
}
