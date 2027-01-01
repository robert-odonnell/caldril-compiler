//# A Date is made from a number or a string, whichever the value is when the program runs
function f(x: number | string): string { return new Date(x).toISOString(); }
function g<T extends string | number>(x: T): number { return new Date(x).getTime(); }
let calls = 0;
const next = (): number | string => { calls++; return calls === 1 ? 5 : "1970-01-01T00:00:00.007Z"; };
console.log(f(0), f("2020-01-02T03:04:05.006Z"), g("1970-01-01"), g(12));
console.log(new Date(next()).getTime(), new Date(next()).getTime(), calls);
//= 1970-01-01T00:00:00.000Z 2020-01-02T03:04:05.006Z 0 12
//= 5 7 2

//# A Date is not made from a number, a string or nothing
function f(x: number | string | undefined) { new Date(x); }
//! TS2769

//# alone Intl formatting needs a library
// spec: CMP-HIL-006(6)
Intl.DateTimeFormat();
//! = Intl formatting is not available yet and will come as a library. Pass formatted text or use a declared formatting service.

//# operator '+=' cannot be applied to types 'Readonly<Date>' and 'number'
let d: Readonly<Date> = new Date(0); d += 1;
//! TS2365

//# setUTCDate updates the date and returns the new instant
const date = new Date(0);
console.log(date.setUTCDate(2), date.toISOString());
//= 86400000 1970-01-02T00:00:00.000Z

//# the left-hand side of an arithmetic operation must be of type 'any', 'number', 'bigint' or an enum type
let d: Readonly<Date> = new Date(0); d - d;
//! TS2362
//! TS2363

//# utc date, instants use utc and retain reference identity
function next(d: Readonly<Date>): Date { return new Date(d.getTime() + 1); }
const a = new Date("2000-02-29T23:15:16.127-02:00");
const b = new Date(Date.UTC(2000, 2, 1, 1, 15, 16, 128));
console.log(a.toISOString(), a.getTime(), a.valueOf());
console.log(a.getUTCFullYear(), a.getUTCMonth(), a.getUTCDate(), a.getUTCDay());
console.log(a.getUTCHours(), a.getUTCMinutes(), a.getUTCSeconds(), a.getUTCMilliseconds());
console.log(b.valueOf() - a.getTime(), a.getTime() < b.getTime(), a.getTime() <= b.getTime(), b.getTime() > a.getTime(), b.getTime() >= a.getTime(), next(a).getTime() === b.getTime(), a === a, a !== new Date(a.getTime()));
//= 2000-03-01T01:15:16.127Z 951873316127 951873316127
//= 2000 2 1 3
//= 1 15 16 127
//= 1 true true true true true true true

//# a whole number of milliseconds from 1970-01-01T00:00:00.000Z
console.log(new Date(0).toISOString(), new Date(5).getTime());
//= 1970-01-01T00:00:00.000Z 5

//# The Date constructor truncates fractional milliseconds.
function make(ms: number): void {
  try { console.log(new Date(ms).getTime()); } catch (e) { if (e instanceof RangeError) console.log("RangeError"); }
}
make(1.5);
//= 1

//# Date accepts a year and month.
console.log(new Date(2020, 1).getMonth());
//= 1

//# unary numeric signs
console.log(+new Date(5));
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# With a clock grant Date.now returns a whole number of milliseconds
console.log(Number.isSafeInteger(Date.now()));
//= true

//# no default text, a template refuses a Date
console.log(`${new Date(0)}`);
//! Implicitly converting an object to text or a number is not in Caldril at level 4. Read a field or call a conversion method explicitly.

//# instanceof Date tells a date in a union and in an unknown value
const show = (v: unknown): string => v instanceof Date ? v.toISOString().slice(0, 10) : typeof v;
type Cell = string | number | Date | null; const text = (c: Cell) => c === null ? "" : c instanceof Date ? "D" + c.getTime() : typeof c === "number" ? c.toFixed(1) : c.toUpperCase();
console.log(show(new Date(0)), show("x"), show({}), show(null), [1, "a", null, new Date(5)].map(text).join());
//= 1970-01-01 string object object 1.0,A,,D5
