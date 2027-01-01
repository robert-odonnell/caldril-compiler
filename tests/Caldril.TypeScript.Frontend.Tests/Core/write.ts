// Public checks for writes which also have typed layout tests. Keep each program at the HIL boundary.

//# level 4 A readonly child stays readonly through a conditional discriminated union.
// spec: CMP-HIL-006(4)
type Json = { kind: "value"; child: { x: number } } | { kind: "none" };
function pick(flag: boolean, json: Json, child: { readonly x: number }): void {
  const result = flag ? ({ kind: "value", child } as const) : json;
  if (result.kind === "value") result.child.x = 1;
}
const frozen: { readonly x: number } = { x: 9 };
pick(true, { kind: "none" }, frozen);
console.log(frozen.x);
//! TS2540

//# level 4 The applied constraint does not permit overwriting a literal discriminant.
// spec: CMP-HIL-006(12)
interface Kinded { kind: string }
interface A { kind: "a" }
function set<T extends Kinded>(x: T): void { x.kind = "b"; }
const a: A = { kind: "a" };
set(a);
console.log(a.kind);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4.
//! Write through the original type or make a separate copy.

//# level 4 Forwarding a type argument does not widen a writable literal.
// spec: CMP-HIL-006(12)
function put<X extends { k: string }>(x: X) { x.k = "z"; }
function lend<Y extends { k: string }>(y: Y) { put(y); }
const held: { k: "a" } = { k: "a" };
lend(held);
console.log(held.k);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4.
//! Write through the original type or make a separate copy.

//# level 4 A readonly object used as a destructuring default remains shared.
// spec: CMP-HIL-006(12)
const s: { readonly a: number } = { a: 1 };
const f = ({ p = s }: { p?: { a: number } }): void => { p.a = 2; };
f({});
console.log(s.a);
//! Treating a readonly member as writable is not in Caldril at level 4.
//! Make a writable copy first.

//# level 4 A callback can return the original tuple through the accumulator.
// spec: CMP-HIL-006(12,13)
function fold<T, A>(items: T[], initial: A, step: (acc: A, item: T) => A): A {
  let acc = initial;
  for (const item of items) acc = step(acc, item);
  return acc;
}
const pairs: [number, number][] = [[1, 5]];
const last = fold(pairs, [1, 0], (best, pair) => pair);
last.push(3);
console.log(pairs[0].length);
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is '[number, number]' and the destination is 'number[]'. Write through the original type or make a separate copy.

//# level 4 A suspended generator keeps an alias of an evolving array.
// spec: CMP-HIL-006(13)
function* items(list: number[]): Generator<number> { for (const item of list) yield item; }
const x = [];
x.push(1);
const later = items(x);
x.push("s");
console.log([...later].length);
//! Sharing the evolving array 'x' across incompatible element types is not in Caldril at level 4. Give the variable an explicit array type that includes every element.

//# level 4 The argument to a generic write must fit the actual key.
// spec: CMP-HIL-006(15)
interface P { name: string; age: number }
function setAny<T>(item: T, key: keyof T, value: T[keyof T]): void { item[key] = value; }
const a: P = { name: "A", age: 1 };
setAny(a, "name", 5);
console.log(a.name);
//! Writing through a key with different member types is not in Caldril at level 4. Select one writable key and pass a value of that member's type.

//# level 4 A homomorphic mapped type preserves the readonly index signature.
// spec: CMP-HIL-006(12,15)
type Columns<E> = { [P in keyof E]: E[P][] };
class Table<E extends Readonly<Record<string, unknown>>> {
  constructor(readonly fields: Columns<E>) {}
  put<K extends keyof E>(key: K, v: E[K][]): void { this.fields[key] = v; }
}
const table = new Table<Readonly<Record<string, number>>>({ a: [1] });
table.put("a", [2]);
console.log(table.fields.a?.join());
//! Treating a readonly member as writable is not in Caldril at level 4.
//! Make a writable copy first.
