import * as O from "./option.ts";
import type { Option } from "./option.ts";
import { describe, parseBooking, parseForm, validateBooking } from "./parsing.ts";
import type { Booking } from "./parsing.ts";
import * as R from "./result.ts";
import type { Result } from "./result.ts";

const num = (n: number): string => String(n);

console.log("-- options");
const three = O.some(3);
const nothing: Option<number> = O.none;
console.log(O.show(O.map(three, (n) => n * 2), num) + " " + O.show(O.map(nothing, (n) => n * 2), num));
console.log(O.show(O.filter(three, (n) => n > 5), num) + " " + O.show(O.filter(three, (n) => n < 5), num));
console.log(String(O.getOr(nothing, 0)) + " " + String(O.getOrElse(three, () => 99)) + " " + O.show(O.orElse(nothing, () => O.some(7)), num));
console.log(O.show(O.zip(three, O.some("x")), ([n, s]) => String(n) + s) + " " + O.show(O.zip(three, nothing), ([a, b]) => String(a + b)));
console.log(O.show(O.fromNullable<string>(null), (s) => s) + " " + O.show(O.fromNullable<string>(undefined), (s) => s) + " " + O.show(O.fromNullable(""), (s) => "'" + s + "'"));
console.log(O.show(O.all([O.some(1), O.some(2), O.some(3)]), (xs) => xs.join("+")) + " " + O.show(O.all([O.some(1), nothing]), (xs) => xs.join("+")));
console.log("compact: " + O.compact([O.some("a"), O.none, O.some("b"), O.none]).join(","));

const stock = new Map<string, number>([["apple", 12], ["pear", 0], ["fig", 3]]);
const halve = (n: number): Option<number> => (n % 2 === 0 ? O.some(n / 2) : O.none);
for (const fruit of ["apple", "pear", "fig", "kiwi"]) {
  const inStock = O.filter(O.lookup(stock, fruit), (n) => n > 0);
  console.log(
    fruit.padEnd(6) +
      O.match(inStock, { some: (n) => String(n) + " in stock", none: () => "unavailable" }) +
      ", half a crate: " +
      O.show(O.flatMap(inStock, halve), num),
  );
}
console.log("first even: " + O.show(O.first([7, 9, 4, 6], (n) => n % 2 === 0), num) + ", first negative: " + O.show(O.first([7, 9], (n) => n < 0), num));

console.log("-- results");
function divide(a: number, b: number): Result<number, string> {
  return b === 0 ? R.err("division by zero") : R.ok(a / b);
}
const showResult = (r: Result<number, string>): string => R.match(r, { ok: (v) => "ok(" + String(v) + ")", err: (e) => "err(" + e + ")" });
console.log(showResult(divide(10, 4)) + " " + showResult(divide(1, 0)));
console.log(showResult(R.map(divide(10, 4), (v) => v * 2)) + " " + showResult(R.andThen(divide(10, 2), (v) => divide(v, 0))));
console.log(showResult(R.mapError(divide(1, 0), (e) => e.toUpperCase())) + " " + showResult(R.orElse(divide(1, 0), () => R.ok(0))));
console.log(String(R.unwrapOr(divide(1, 0), -1)) + " " + O.show(R.toOption(divide(9, 3)), num) + " " + O.show(R.toOption(divide(9, 0)), num));
const quotients = [divide(8, 2), divide(9, 3), divide(1, 0), divide(5, 0)];
console.log(R.match(R.collect(quotients), { ok: (vs) => vs.join(","), err: (e) => "first error: " + e }));
console.log(R.match(R.collect(quotients.slice(0, 2)), { ok: (vs) => "all ok: " + vs.join(","), err: (e) => e }));
const parts = R.partition(quotients);
console.log("partition: " + String(parts.values.length) + " values, " + String(parts.errors.length) + " errors");
console.log(R.match(R.combine(divide(6, 3), divide(1, 4)), { ok: ([a, b]) => String(a + b), err: (e) => e }));
console.log(R.match(R.attempt(() => [1, 2, 3].map((n) => n * n).join(" ")), { ok: (v) => v, err: (e) => e }));
console.log(
  R.match(
    R.attempt<number>(() => {
      throw new RangeError("negative length");
    }),
    { ok: (v) => String(v), err: (e) => "caught: " + e },
  ),
);

console.log("-- booking forms");
function showBooking(b: Booking): string {
  return (
    b.name + " <" + b.email + ">, " + String(b.guests) + " guest(s), " + String(b.nights) + " night(s)" +
    O.match(b.note, { some: (note) => ", note: " + note, none: () => "" })
  );
}
const forms = [
  "name=Mira&email=Mira@Example.org&guests=2&nights=3&note=late arrival",
  "name=Otto&email=otto@example.org&guests=4&nights=1",
  "name=&email=nobody&guests=two&nights=45",
  "email=x@y.z&guests=9&nights=0&name=Pia",
  "name=Quinn&email=quinn@host.&guests=1.5",
  "",
];
for (const text of forms) {
  const form = parseForm(text);
  const quick = parseBooking(form);
  const full = validateBooking(form);
  console.log("[" + (text === "" ? "(empty)" : text) + "]");
  console.log("  first: " + R.match(quick, { ok: showBooking, err: describe }));
  console.log("  all:   " + R.match(full, { ok: showBooking, err: (errors) => String(errors.length) + " problem(s): " + errors.map(describe).join("; ") }));
}
const valid = R.partition(forms.map((text) => parseBooking(parseForm(text))));
const nights = valid.values.reduce((total, booking) => total + booking.nights * booking.guests, 0);
console.log(String(valid.values.length) + " valid bookings, " + String(nights) + " guest-nights; first errors by kind: " + valid.errors.map((e) => e.kind).join(", "));
