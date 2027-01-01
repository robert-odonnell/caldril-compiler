//# a void method that the classes of a union each declare gives undefined where its value is used
class A { m(): void { console.log("A"); } } class B { b = 1; m(): void { console.log("B"); } }
function show(u: unknown): void { console.log(u === undefined, typeof u); }
function f(x: A | B): void { const r = x.m(); show(r); console.log(x.m()); const u: unknown = x.m(); show(u); show([x.m()][0]); }
f(new A()); f(new B());
//= A
//= true undefined
//= A
//= undefined
//= A
//= true undefined
//= A
//= true undefined
//= B
//= true undefined
//= B
//= undefined
//= B
//= true undefined
//= B
//= true undefined

//# the void method of a union that holds a library's class gives undefined
import { Bell } from "Bells/bell.ts";
class Drum { size = 1; ring(): void { console.log("boom"); } }
function f(x: Bell | Drum): void { const r = x.ring(); console.log(r); const u: unknown = x.ring(); console.log(u === undefined); }
f(new Drum()); f(new Bell());
//@ Bells/bell.ts
export class Bell { tone = "a"; ring(): void { console.log("ding"); } }
//= boom
//= undefined
//= boom
//= true
//= ding
//= undefined
//= ding
//= true

//# a generic subclass keeps its tag through a closed base view
class Node<T> { value: T; constructor(value: T) { this.value = value; } } class Wrap<T> extends Node<number> { tag: T; constructor(tag: T) { super(1); this.tag = tag; } } const n: Node<number> = new Wrap<string>("x"); if (n instanceof Wrap) { console.log(n.tag); }
//= x

//# a narrowed generic subclass can read its inherited type argument
interface P { x: number; name?: string }
class C { constructor(public n: number) {} }
class Node<T> { constructor(readonly value: T) {} }
class Leaf<T> extends Node<T> { leaf(): T { return this.value; } }
const n: Node<number> = new Leaf<number>(1); if (n instanceof Leaf) console.log(n.leaf());
//= 1

//# an instanceof check exposes the stored value of a generic subclass
class Shape { area(): number { return 0; } } class Tagged<T> extends Shape { tag: T; constructor(tag: T) { super(); this.tag = tag; } } const u: Shape = new Tagged<number>(7); if (u instanceof Tagged) { console.log(u.tag); }
//= 7

//# a generic class constructor works as a filter test
class Shape { area(): number { return 0; } }
class Tagged<T> extends Shape { tag: T; constructor(tag: T) { super(); this.tag = tag; } }
const shapes: Shape[] = [new Tagged<number>(7), new Shape()];
console.log(shapes.filter(one => one instanceof Tagged).length);
//= 1

//# level 3 a filter whose test names the arguments of the generic class
class Shape { area(): number { return 0; } }
class Tagged<T> extends Shape { tag: T; constructor(tag: T) { super(); this.tag = tag; } }
const shapes: Shape[] = [new Tagged<number>(7), new Shape()];
const tagged = shapes.filter((one): one is Tagged<number> => one instanceof Tagged);
console.log(tagged.length, tagged[0]!.tag + 1);
//= 1 8

//# level 3 object domain, object assertion checks the value in the shared carrier
function checked(x: {}): object { return x as object; }
const f = () => 42;
console.log(checked(f) === f, typeof checked([2]));
checked(0);
//^ trap TypeMismatch: main.ts:1:42: expected a value of type object

//# object domain, references keep identity and primitives keep their values
type Present = {};
function keep(x: object): object { return x; }
function present(x: Present): Present { return x; }
function score(x: {}): number {
    if (typeof x === "number") return x + 1;
    if (typeof x === "string") return x.length;
    return 0;
}
const a = [1];
const f = () => 42;
const o = { x: 1 };
console.log(keep(a) === a, keep(f) === f, keep(o) === o);
console.log(typeof keep(f), present(false) === false, present("") === "", score(0), score("abc"));
console.log(keep({}) === keep({}));
class Box { constructor(public value: {}) {} }
const b = new Box(0);
const values: {}[] = [b.value, o, f];
b.value = false;
console.log(values[0] === 0, values[1] === o, values[2] === f, b.value === false);
function same(x: object | null): boolean { return x !== null && x === o; }
console.log(same(null), same(o));
let inferred = {};
inferred = 7;
console.log(score(inferred));
//= true true true
//= function true true 1 3
//= false
//= true true true true
//= false true
//= 8

//# representation join, conditional builds the fresh branch as its union member
type Json = { kind: "null" } | { kind: "text", value: string };
function label(json: Json): string {
  return json.kind === "text" ? json.value : json.kind;
}
function run(json: Json, flag: boolean): void {
  const left = flag ? ({ kind: "null" } as const) : json;
  const right = flag ? json : ({ kind: "null" } as const);
  console.log(label(left) + " " + label(right) + " " + ((flag ? right : left) === json));
}
run({ kind: "text", value: "hello" }, true);
run({ kind: "text", value: "hello" }, false);
//= null hello true
//= hello null true

//# level 3 representation join, empty nested literals use their resolved containing slots
const rows = [[], ["west"], []];
rows[0].push("east");
const cube = [[[]], [["north"]]];
cube[0][0].push("south");
const boxes = [{ items: [] }, { items: [7] }];
boxes[0].items.push(8);
console.log(cube[0][0][0] + " " + boxes[0].items[0]);
const box: { items: number[] } = { items: [] };
box.items.push(7);
console.log(rows[0][0] + " " + rows[1][0] + " " + rows[2].length + " " + box.items[0]);
//= south 8
//= east west 0 7

//# representation join, generic union parameter accepts the original array and a fresh spread
function count<T>(xs: (T | number)[]): number { return xs.length; }
const xs: (number | string)[] = [1, "two"];
console.log(count<string>(xs));
console.log(count<string>([...xs]));
//= 2
//= 2

//# level 3 representation join, nullish selection preserves the stamped element type
interface Copy { branch: string }
interface Book extends Copy { title: string }
class Shelf<T extends Copy> {
  pick(items: T[], branch: string): T {
    return items.find(c => c.branch === branch) ?? items[0];
  }
}
const books: Book[] = [{ branch: "a", title: "first" }, { branch: "b", title: "second" }];
function choose<T>(x: T, y: T): T { return x ?? y; }
console.log(choose<string | undefined>(undefined, "found"));
const shelf = new Shelf<Book>();
console.log(shelf.pick(books, "b").title + " " + (shelf.pick(books, "other") === books[0]));
//= found
//= second true

//# level 3 representation join, spread keeps element and closure identity across views
interface Column { title: string; readonly value: (n: number, i: number) => string; width?: number }
const columns = [{ title: "x", value: (n: number) => String(n) }];
const same: { title: string; value: (n: number) => string }[] = columns;
const copy: Column[] = [...columns];
copy[0].width = 6;
console.log(same === columns, copy[0] === columns[0], columns[0].value === copy[0].value);
console.log(copy[0].value(42, 1) + " " + copy[0].width);
//= true true true
//= 42 6

//# type representation, a conditional of a class and a literal joins at their union
class Dog { name = "rex"; }
const pick = (b: boolean) => (b ? new Dog() : { age: 3 });
const d = pick(true);
const o = pick(false);
console.log(d instanceof Dog, o instanceof Dog, typeof d);
function f(b: boolean) {
  if (b) {
    return 1;
  }
  return { x: 2 };
}
const r = f(false);
console.log(typeof r === "number" ? r : r.x);
const n = 1;
const v = n > 0 ? n : { x: n };
console.log(typeof v);
//= true false object
//= 2
//= number

//# type representation, a generic class holds a nullable instance and a nullable type parameter
class ListNode<T> {
  next: ListNode<T> | null = null;
  constructor(public value: T) {}
}
class Stack<T> {
  private head: ListNode<T> | null = null;
  private count = 0;
  push(value: T): void {
    const node = new ListNode(value);
    node.next = this.head;
    this.head = node;
    this.count++;
  }
  pop(): T | undefined {
    const node = this.head;
    if (node === null) {
      return undefined;
    }
    this.head = node.next;
    this.count--;
    return node.value;
  }
  peek(): T | undefined {
    return this.head?.value;
  }
  first(fallback: T): T {
    return this.peek() ?? fallback;
  }
  get size(): number {
    return this.count;
  }
}
const numbers = new Stack<number>();
console.log(numbers.pop() === undefined, numbers.first(-1));
numbers.push(1);
numbers.push(2);
console.log(numbers.peek(), numbers.size, numbers.pop(), numbers.pop(), numbers.pop() === undefined);
const words = new Stack<string>();
words.push("a");
words.push("b");
console.log(words.first("z") + words.pop() + words.pop() + (words.peek() ?? "-"));
//= true -1
//= 2 2 2 1 true
//= bba-

//# type representation, a generic interface crosses into and out of generic code
interface Cell<T> { label: string; value: T }
function show<T>(cell: Cell<T>, text: (value: T) => string): string {
  return cell.label + "=" + text(cell.value);
}
function update<T>(cell: Cell<T>, value: T): void {
  cell.value = value;
}
function make<T>(label: string, value: T): Cell<T> {
  return { label, value };
}
const n: Cell<number> = { label: "n", value: 3 };
console.log(show(n, (v) => String(v * 2)));
update(n, 9);
console.log(n.value + 1);
const s = make("s", "text");
console.log(s.value.length, show(s, (v) => v.toUpperCase()));
function total<T>(cells: Cell<T>[], weight: (value: T) => number): number {
  let sum = 0;
  for (const cell of cells) {
    sum += weight(cell.value);
  }
  return sum;
}
const cells: Cell<number>[] = [n, { label: "m", value: 4 }, make("k", 5)];
console.log(total(cells, (v) => v));
//= n=6
//= 10
//= 4 s=TEXT
//= 18

//# level 3 type representation, a generic interface inside a generic class
interface TreeNode<T> { value: T; left: TreeNode<T> | null; right: TreeNode<T> | null }
class Tree<T> {
  private root: TreeNode<T> | null = null;
  constructor(private readonly compare: (a: T, b: T) => number) {}
  insert(value: T): void {
    const node: TreeNode<T> = { value, left: null, right: null };
    if (this.root === null) {
      this.root = node;
      return;
    }
    let current = this.root;
    while (true) {
      if (this.compare(value, current.value) < 0) {
        if (current.left === null) {
          current.left = node;
          return;
        }
        current = current.left;
      } else {
        if (current.right === null) {
          current.right = node;
          return;
        }
        current = current.right;
      }
    }
  }
  min(): T | undefined {
    let current = this.root;
    if (current === null) {
      return undefined;
    }
    while (current.left !== null) {
      current = current.left;
    }
    return current.value;
  }
  toArray(): T[] {
    const out: T[] = [];
    const walk = (node: TreeNode<T> | null): void => {
      if (node === null) {
        return;
      }
      walk(node.left);
      out.push(node.value);
      walk(node.right);
    };
    walk(this.root);
    return out;
  }
}
const numbers = new Tree<number>((a, b) => a - b);
console.log(numbers.min() === undefined);
for (const v of [5, 2, 8, 1, 9, 3]) {
  numbers.insert(v);
}
console.log(numbers.min(), numbers.toArray().join(" "));
const words = new Tree<string>((a, b) => (a < b ? -1 : a > b ? 1 : 0));
for (const w of ["pear", "apple", "fig"]) {
  words.insert(w);
}
console.log(words.min() + " " + words.toArray().join(","));
//= true
//= 1 1 2 3 5 8 9
//= apple apple,fig,pear

//# type representation, a generic union alias with never
type Result<T, E = string> = { ok: true; value: T } | { ok: false; error: E };
function ok<T>(value: T): Result<T, never> {
  return { ok: true, value };
}
function err<E>(error: E): Result<never, E> {
  return { ok: false, error };
}
function map<T, U, E>(result: Result<T, E>, fn: (value: T) => U): Result<U, E> {
  return result.ok ? ok(fn(result.value)) : result;
}
function unwrapOr<T, E>(result: Result<T, E>, fallback: T): T {
  return result.ok ? result.value : fallback;
}
function parse(text: string): Result<number> {
  const n = parseInt(text);
  return n === n ? ok(n) : err("not a number: " + text);
}
const good = parse("21");
const bad = parse("x");
console.log(unwrapOr(map(good, (n) => n * 2), -1), unwrapOr(map(bad, (n) => n * 2), -1));
if (!bad.ok) {
  console.log(bad.error);
}
const lengths = map(ok("abc"), (s) => s.length);
console.log(lengths.ok ? lengths.value : -1);
//= 42 -1
//= not a number: x
//= 3

//# type representation, a literal under a union without a discriminant is the member declaring its keys
type Entry = { name: string; size?: number } | { name: string; children?: Entry[] };
function childCount(e: Entry): number {
  if ("children" in e && e.children !== undefined) {
    return e.children.length;
  }
  return 0;
}
function sizeOf(e: Entry): number {
  return "size" in e ? e.size ?? 0 : -1;
}
const file: Entry = { name: "a.txt", size: 3 };
const dir: Entry = { name: "src", children: [file, { name: "b.txt", size: 5 }] };
console.log(childCount(file), childCount(dir), sizeOf(file), sizeOf(dir));
console.log(file.name + " " + dir.name);
//= 0 2 3 -1
//= a.txt src

//# type representation, a member typed by a string constrained parameter
interface Transition<S extends string, E extends string> { from: S; event: E; to: S; guard?: () => boolean }
class Machine<S extends string, E extends string> {
  private current: S;
  private readonly path: S[];
  constructor(initial: S, private readonly transitions: Transition<S, E>[]) {
    this.current = initial;
    this.path = [initial];
  }
  send(event: E): S {
    for (const t of this.transitions) {
      if (t.from === this.current && t.event === event && (t.guard === undefined || t.guard())) {
        this.current = t.to;
        this.path.push(t.to);
        break;
      }
    }
    return this.current;
  }
  history(): readonly S[] {
    return this.path;
  }
}
type Light = "red" | "green" | "amber";
let allowed = false;
const light = new Machine<Light, "next" | "stop">("red", [
  { from: "red", event: "next", to: "green" },
  { from: "green", event: "next", to: "amber" },
  { from: "amber", event: "next", to: "red", guard: () => allowed },
  { from: "green", event: "stop", to: "red" },
]);
console.log(light.send("next") + " " + light.send("next") + " " + light.send("next"));
allowed = true;
console.log(light.send("next") + " " + light.send("stop") + " " + light.history().join(">"));
//= green amber amber
//= red red red>green>amber>red

//# type representation, a method returning this returns the receivers class
class A {
  v = 1;
  self() {
    return this;
  }
  bump(): this {
    this.v++;
    return this;
  }
}
class B extends A {
  w = 2;
}
console.log(new B().self().w);
const b = new B();
console.log(b.bump().bump().w, b.v);
class Builder<T> {
  private readonly items: T[] = [];
  add(item: T): this {
    this.items.push(item);
    return this;
  }
  get count(): number {
    return this.items.length;
  }
}
console.log(new Builder<string>().add("a").add("b").count);
//= 2
//= 2 3
//= 2

//# type representation, a recursive union and in on a union
type Json = { kind: "num"; value: number } | { kind: "str"; text: string } | { kind: "arr"; items: Json[] };
function show(j: Json): string {
  switch (j.kind) {
    case "num": return String(j.value);
    case "str": return '"' + j.text + '"';
    case "arr": return "[" + j.items.map(show).join(",") + "]";
  }
}
const doc: Json = { kind: "arr", items: [{ kind: "num", value: 1 }, { kind: "arr", items: [{ kind: "str", text: "x" }] }, { kind: "num", value: 2 }] };
console.log(show(doc));
type A = { a: number };
type B = { b: string; c?: number };
function pick(x: A | B): string {
  if ("a" in x) {
    return "A" + x.a;
  }
  return "B" + x.b + ("c" in x ? "+" : "-");
}
console.log(pick({ a: 1 }) + " " + pick({ b: "q" }) + " " + pick({ b: "r", c: 2 }));
//= [1,["x"],2]
//= A1 Bq- Br+

//# type representation, a tagged union of object types narrows by its discriminant
type Shape =
  | { kind: "circle"; radius: number; label?: string }
  | { kind: "square"; side: number }
  | { kind: "rect"; width: number; height: number };
function area(s: Shape): number {
  switch (s.kind) {
    case "circle": return 3 * s.radius * s.radius;
    case "square": return s.side * s.side;
    case "rect": return s.width * s.height;
  }
}
function describe(s: Shape): string {
  if (s.kind === "circle") {
    return "circle " + s.radius + " " + (s.label ?? "-");
  }
  return s.kind + " " + area(s);
}
const shapes: Shape[] = [{ kind: "circle", radius: 2 }, { kind: "square", side: 3 }, { kind: "rect", width: 2, height: 5 }, { kind: "circle", radius: 1, label: "unit" }];
let total = 0;
for (const s of shapes) {
  total += area(s);
  console.log(describe(s));
}
console.log(total);
console.log(shapes.map((s) => s.kind).join(","));
//= circle 2 -
//= square 9
//= rect 10
//= circle 1 unit
//= 34
//= circle,square,rect,circle

//# type representation, an array of a generic interface in a parameter property
interface Column<Row> { title: string; width?: number; value: (row: Row) => string }
class Table<Row> {
  private readonly rows: Row[] = [];
  constructor(private readonly columns: Column<Row>[]) {}
  add(row: Row): void {
    this.rows.push(row);
  }
  render(): string {
    const lines: string[] = [];
    const header: string[] = [];
    for (const column of this.columns) {
      header.push(column.title.padEnd(column.width ?? 6));
    }
    lines.push(header.join("|"));
    for (const row of this.rows) {
      const cells: string[] = [];
      for (const column of this.columns) {
        cells.push(column.value(row).padEnd(column.width ?? 6));
      }
      lines.push(cells.join("|"));
    }
    return lines.join("\n");
  }
}
interface Planet { name: string; moons: number }
const table = new Table<Planet>([
  { title: "name", width: 8, value: (p) => p.name },
  { title: "moons", value: (p) => String(p.moons) },
]);
table.add({ name: "Earth", moons: 1 });
table.add({ name: "Mars", moons: 2 });
console.log(table.render());
//= name    |moons 
//= Earth   |1     
//= Mars    |2     

//# type representation, an object type holds arrays and unions
interface Rule { name: string; born: number[]; survives: number[] }
const life: Rule = { name: "B3/S23", born: [3], survives: [2, 3] };
const high: Rule = { name: "B36/S23", born: [3, 6], survives: [2, 3] };
function check(rule: Rule, alive: boolean, neighbours: number): boolean {
  return alive ? rule.survives.includes(neighbours) : rule.born.includes(neighbours);
}
console.log(check(life, false, 6), check(high, false, 6), check(life, true, 2));
high.born.push(8);
console.log(high.born.length, high.name, high.born.join(","));
type Statement = { owner: string; lines: string[]; balance: number | string; note?: string[] };
function statement(owner: string): Statement {
  return { owner, lines: ["opened", "deposit 10"], balance: 10 };
}
const st = statement("ann");
st.lines.push("withdraw 3");
console.log(st.owner + ": " + st.lines.join("; ") + " (" + st.balance + ") " + (st.note === undefined));
//= false true true
//= 3 B36/S23 3,6,8
//= ann: opened; deposit 10; withdraw 3 (10) true

//# level 3 type representation, an object type holds collections and optional generic members
interface State { counts: Map<string, number>; tags: Set<string>; onChange?: (n: number) => void; value: number | string }
const st: State = { counts: new Map<string, number>(), tags: new Set<string>(), value: "v" };
st.counts.set("a", 1);
st.tags.add("x");
console.log(st.counts.get("a"), st.tags.has("x"), st.onChange === undefined, typeof st.value);
st.onChange = (n) => console.log("changed", n);
if (st.onChange !== undefined) st.onChange(5);
interface Opt<T> { value?: T; label: string }
function valueOr<T>(o: Opt<T>, d: T): T { return o.value ?? d; }
console.log(valueOr({ label: "a" }, 3), valueOr({ label: "b", value: 4 }, 3));
function levels<T>(xs: T[]): T[][] { const out: T[][] = []; out.push(xs); out.push([xs[0]]); return out; }
const lv = levels([1, 2, 3]);
console.log(lv.length, lv[0].length, lv[1][0]);
//= 1 true true string
//= changed 5
//= 3 4
//= 2 3 1

//# type representation, an object type may be absent
interface Item { value: number; next: Item | null }
let head: Item | null = null;
for (let i = 1; i <= 4; i++) {
  head = { value: i, next: head };
}
let sum = 0;
const seen: number[] = [];
for (let n = head; n !== null; n = n.next) {
  sum += n.value;
  seen.push(n.value);
}
console.log(sum, seen.join(" "));
interface Sized { size: number }
class Box { size = 7; }
let s: Sized | null = new Box();
console.log(s === null ? -1 : s.size);
s = null;
console.log(s === null);
function sizeOf(x: Sized | undefined): number {
  return x?.size ?? -2;
}
console.log(sizeOf(new Box()), sizeOf(undefined), sizeOf({ size: 3 }));
//= 10 4 3 2 1
//= 7
//= true
//= 7 -2 3

//# level 3 type representation, arrays of type parameters and fresh arrays
function sum(xs: readonly number[]): number {
  let s = 0;
  for (const x of xs) {
    s += x;
  }
  return s;
}
console.log(sum([]), sum([1, 2]));
function count<T>(xs: readonly T[]): number {
  return xs.length;
}
console.log(count<number>([]), count(["a", "b"]));
function bins(): { from: number; to: number; count: number }[] {
  const out: { from: number; to: number; count: number }[] = [];
  for (let i = 0; i < 3; i++) {
    out.push({ from: i, to: i + 1, count: i * 2 });
  }
  return out;
}
const b = bins();
console.log(b.length, b[2].count, b[1].from);
function collect<T>(items: T[], keep: (item: T) => boolean): T[] {
  const out: T[] = [];
  for (let i = 0; i < items.length; i++) {
    if (keep(items[i])) {
      out.push(items[i]);
    }
  }
  return out;
}
console.log(collect([1, 2, 3, 4], (n) => n % 2 === 0).join(",") + " " + collect(["a", "bb", "c"], (s) => s.length === 1).join(""));
//= 0 3
//= 0 2
//= 3 4 1
//= 2,4 ac

//# alone type representation, generic interfaces nest and a promise holds a view
interface Cell<T> { value: T }
class Box<T> { constructor(public item: T) {} }
const b = new Box<Cell<number>>({ value: 4 });
console.log(b.item.value);
interface Pair<A, B> { first: A; second: B }
function swap<A, B>(p: Pair<A, B>): Pair<B, A> { return { first: p.second, second: p.first }; }
const s = swap({ first: 1, second: "x" });
console.log(s.first + s.second);
interface Wrapper<T> { inner: Cell<T>; tag: string }
function unwrap<T>(w: Wrapper<T>): T { return w.inner.value; }
console.log(unwrap({ inner: { value: true }, tag: "t" }));
type Maybe<T> = { some: true; value: T } | { some: false };
function get<T>(m: Maybe<T>, d: T): T { return m.some ? m.value : d; }
console.log(get<number>({ some: false }, 5), get({ some: true, value: 6 }, 5));
async function later(): Promise<Cell<string> | null> { return { value: "async" }; }
const c = await later();
console.log(c === null ? "none" : c.value);
interface Doc { id: number; text: string }
async function fetchDoc(id: number): Promise<Doc> { return { id, text: "doc" + id }; }
async function all(): Promise<number> { const a = await fetchDoc(1); const b = await fetchDoc(2); return a.id + b.id; }
console.log(await all(), (await fetchDoc(3)).text);
//= 4
//= x1
//= true
//= 5 6
//= async
//= 3 doc3

//# type representation, instanceof narrows a view to a class
interface Shape {
  readonly name: string;
  area(): number;
}
class Square implements Shape {
  readonly name = "square";
  constructor(readonly side: number) {}
  area(): number {
    return this.side * this.side;
  }
}
class Circle implements Shape {
  readonly name = "circle";
  constructor(readonly radius: number) {}
  area(): number {
    return 3 * this.radius * this.radius;
  }
}
const shapes: Shape[] = [new Square(2), new Circle(1), new Square(3)];
for (const shape of shapes) {
  const extra = shape instanceof Square ? " side " + shape.side : "";
  console.log(shape.name + " " + shape.area() + extra);
}
function largestSquare(all: readonly Shape[]): number {
  let best = 0;
  for (const s of all) {
    if (s instanceof Square && s.side > best) {
      best = s.side;
    }
  }
  return best;
}
console.log(largestSquare(shapes));
//= square 4 side 2
//= circle 3
//= square 9 side 3
//= 3

//# union write, a write reaches the member the object holds
type Plain = { kind: "plain"; x: number };
type Loose = { kind: "loose"; x: number | string };
class Counter { kind = "counter" as const; x = 0; }
type Any = Plain | Loose | Counter;
let reads = 0;
function reset(item: Any): Any { reads++; return item; }
const plain: Plain = { kind: "plain", x: 1 };
const loose: Loose = { kind: "loose", x: "s" };
const counter = new Counter();
for (const item of [plain, loose, counter]) reset(item).x = 7;
console.log(`${plain.x} ${loose.x} ${counter.x} ${reads}`);
//= 7 7 7 3

//# project export, a union of classes over a generic base is held as the nearest closed class
import { A, B, C, D, rooted, plain } from "Core/core.ts";
function mine(x: A | B): string { return x instanceof A ? `a${x.id}` : `b${x.id}`; }
function own(x: C | D): string { return x instanceof C ? "c" : "d"; }
const a: A | B = new A(1, 2);
const b: A | B = new B(3, "s");
console.log(`${rooted(a)} ${rooted(b)} ${mine(a)} ${mine(b)} ${plain(new D(4))} ${own(new C(5))}`);
//@ Core/core.ts
export class Root { constructor(readonly id: number) {} }
export class Box<T> extends Root { constructor(id: number, readonly v: T) { super(id); } }
export class A extends Box<number> {}
export class B extends Box<string> {}
export class Plain<T> { constructor(readonly v: T) {} }
export class C extends Plain<number> {}
export class D extends Plain<number> {}
export function rooted(x: A | B): number { return x.id; }
export function plain(x: C | D): string { return x instanceof C ? `c${x.v}` : `d${x.v}`; }
//= 1 3 a1 b3 d4 c

//# A union of classes only is held as their nearest common base class that is not generic
class Shape { constructor(readonly sides: number) {} name(): string { return "shape"; } }
class Tri extends Shape { constructor() { super(3); } override name(): string { return "a"; } }
class Quad extends Shape { constructor() { super(4); } override name(): string { return "b"; } }
function asShape(x: Tri | Quad): Shape { return x; }
const xs: (Tri | Quad)[] = [new Tri(), new Quad()];
for (const x of xs) { console.log(x.sides); console.log(x.name()); }
console.log(asShape(xs[1]!).sides);
//= 3
//= a
//= 4
//= b
//= 4

//# in Object when there is none
class A { readonly a = 1; } class B { readonly b = 2; }
function f(x: A | B): number { return x instanceof A ? x.a : x.b; }
console.log(f(new A())); console.log(f(new B()));
//= 1
//= 2

//# a method is called on a union with an instance of a generic class, whose method takes fewer parameters
class Dog { bark = 1; speak(times: number): number { return times; } get(): boolean { return true; } }
class Cat { meow = 1; speak(times: number, loud?: boolean): number { return times + (loud === undefined ? 10 : 20); } get(): boolean { return false; } }
class Box<T> { constructor(readonly value: T) {} speak(times: number): string { return typeof this.value + times; } get(): T { return this.value; } }
const speak = (u: Dog | Cat | Box<string>) => u.speak(1);
const get = (u: Dog | Box<string> | Box<number>) => u.get();
console.log(speak(new Dog()), speak(new Cat()), speak(new Box("b")));
console.log(get(new Dog()), get(new Box("s")), get(new Box(2)));
//= 1 11 string1
//= true s 2

//# accepted forms, a union of primitives has text
const text = (x: number | string) => x.toString();
const maybe = (x?: number | string) => x?.toString();
console.log(text(1), text("a"), maybe());
//= 1 a undefined

//# A union may have interfaces and type literals as members (a tagged union), beside classes, arrays and primitives
interface Circle { readonly kind: "circle" }
class C { readonly kind = "class"; }
type U = Circle | { readonly kind: "literal" } | C | number[] | number | string;
function f(u: U): string {
  if (typeof u === "number") { return "number"; }
  if (typeof u === "string") { return "string"; }
  if (Array.isArray(u)) { return "array"; }
  return u.kind;
}
const all: U[] = [{ kind: "circle" }, { kind: "literal" }, new C(), [1], 1, "s"];
for (const u of all) { console.log(f(u)); }
//= circle
//= literal
//= class
//= array
//= number
//= string

//# an object type may be absent (`Node | null`)
interface Node { readonly value: number; readonly next: Node | null }
const n: Node = { value: 1, next: null };
console.log(n.next === null ? "none" : "some");
const m: Node | null = { value: 0, next: n };
console.log(m.next?.value);
//= none
//= 1

//# level 3 the narrowed value is checked to be of that member's view, so no value is read as another member
interface A { kind: string; readonly a: number }
interface B { kind: string; readonly b: string }
function isA(x: A | B): x is A { return true; }
const x: A | B = { kind: "b", b: "text" };
function read(u: A | B): number { return isA(u) ? u.a : 0; }
console.log(read(x));
//^ trap TypeMismatch: main.ts:5:42: PredicateHolds

//# each member takes the arguments at its own parameters: wider, optional, defaulted and rest ones
class A { f(n: number | string): string { return `a${n}`; } }
class B { f(n: number, m?: string): string { return `b${n}${m}`; } }
class C { f(n: number, m: string = "d", ...r: number[]): string { return `c${n}${m}${r.length}`; } }
class D { f(...all: (number | string)[]): number { return all.length; } }
function one(u: A | B | C | D): string | number { return u.f(1); }
function two(u: B | C | D): string | number { return u.f(1, "z"); }
console.log(one(new A()), one(new B()), one(new C()), one(new D()));
console.log(two(new B()), two(new C()), two(new D()));
class P { x = 1; }
class Q extends P { y = 2; }
class Reads { of(p: P): number { return p.x; } }
class Shows { of(p: { x: number }): string { return "x" + p.x; } }
const show = (u: Reads | Shows, q: Q) => u.of(q);
console.log(show(new Reads(), new Q()), show(new Shows(), new Q()));
//= a1 b1undefined c1d0 1
//= b1z c1z0 2
//= 1 x1

//# a literal is made at one type, so it is not passed to members that declare several
class A { f(p: number[]): number { return p.length; } }
class B { f(p: (number | string)[]): string { p.push("x"); return p.join(); } }
function g(u: A | B): number | string { return u.f([1, 2]); }
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]'. Write through the original type or make a separate copy.

//# a callback accepting a union can serve both receiver methods
class A { each(f: (n: number) => void): void { f(1); } }
class B { each(f: (n: string) => void): void { f("q"); } }
function g(u: A | B): void { const show = (n: number | string) => { console.log(n); }; u.each(show); }
g(new A()); g(new B());
//= 1
//= q

//# a method that a string and an array both have is called on a value that is one of them
let n = 0;
function next(): number { return ++n; }
function f(u: string | string[], s: string): string { return [u.includes(s), u.indexOf(s), u.lastIndexOf(s), u.slice(next()).length, u.at(-1), n].join(); }
console.log(f("abca", "a"), f(["a", "b"], "b"));
class Animal { n = 1; }
class Dog extends Animal {}
function first(u: string | readonly Animal[]): string { const r = u.slice(0, 1); if (typeof r === "string") return r; r.push(new Animal()); return `${r.length} ${u.length}`; }
const dogs: Dog[] = [new Dog()];
console.log(first("xyz"), first(dogs));
//= true,0,3,3,a,1 true,1,1,0,b,2
//= x 2 1

//# level 3 a method that only reads is called on one of several arrays, as on an array of all their elements
interface S { kind: "s"; r: number }
interface T { kind: "t"; w: number }
function show(u: string[] | number[]): string { return `${u.map(v => typeof v).join()} ${u.join("+")} ${u.filter(v => v !== 1).length} ${u.some(v => v === "a")} ${u.find(v => v === 2)}`; }
console.log(show([1, 2]));
console.log(show(["a"]));
function sum(u: S[] | T[]): number { let t = 0; u.forEach(v => { t += v.kind === "s" ? v.r : v.w; }); for (const v of u) t += v.kind === "s" ? v.r : v.w; const [v] = u; return t + [...u].length + (v.kind === "s" ? 100 : 200); }
console.log(sum([{ kind: "s", r: 1 }]), sum([{ kind: "t", w: 5 }]));
//= number,number 1+2 1 false 2
//= string a 1 true undefined
//= 103 211

//# a slice can be read through a union of array receivers
function f(u: string[] | number[]): number { return u.slice(1).length; }
console.log(f([1, 2]), f(["a", "b", "c"]));
//= 1 2

//# level 4 a callback cannot take an unrelated class from the other array
class B { n = 1; }
class C { n = 2; c = 1; }
function f(u: B[] | C[]): number { let t = 0; u.forEach(v => { t += v.n; }); return t; }
console.log(f([new B()]), f([new C()]));
//! Using a plain object as a class instance is not in Caldril at level 4. The source type is 'C' and the destination is 'B'. Construct an instance with new.

//# a callback for both classes reads either array
class B { n = 1; }
class C { n = 2; c = 1; }
function f(u: B[] | C[]): number { let t = 0; u.forEach((v: B | C) => { t += v.n; }); return t; }
console.log(f([new B()]), f([new C()]));
//= 1 2

//# a callback whose parameter has the type of all the elements is called with them
class B { n = 1; }
class C { n = 2; c = 1; }
function f(u: B[] | C[]): number { let t = 0; u.forEach((v: B | C) => { t += v.n; if (v instanceof C) t += 10; }); return t; }
console.log(f([new B()]), f([new C(), new C()]));
//= 1 24

//# a method is called on a union with interfaces, and the result has the type of both
interface A { readonly kind: "a"; f(n: number): string }
interface B { readonly kind: "b"; f(n: number): number }
class C { f(n: number): { v: number } { return { v: n }; } }
function call(u: A | B): string | number { return u.f(1); }
console.log(call({ kind: "a", f: n => `a${n}` }), call({ kind: "b", f: n => n + 1 }));
function run(u: A | C | undefined): void { u?.f(1); console.log(u === undefined); }
run(new C()); run(undefined);
//= a1 2
//= false
//= true

//# a function in a field is read, then the arguments are evaluated, and it is called as its own member declares it
type E = { kind: "a"; fn: (n: number) => { v: number } } | { kind: "b"; fn: (n: number) => { v: string } };
const v = (e: E) => e.fn(3).v;
console.log(v({ kind: "a", fn: n => ({ v: n }) }), v({ kind: "b", fn: n => ({ v: "s" + n }) }));
const log: string[] = [];
class A { get f(): (x: number) => number { log.push("read"); return x => x; } }
class B { f(x: number): string { log.push("run"); return "b" + x; } }
const arg = (): number => { log.push("argument"); return 1; };
const at = (u: A | B) => u.f(arg());
console.log(at(new A()), at(new B()), log.join());
//= 3 s3
//= 1 b1 read,argument,argument,run

//# A write through an unnarrowed union whose members do not all declare a writable data member the value fits
type A = { x: number, a: number }; type B = { x: string, b: number }; function set(u: A | B, v: number | string) { u.x = v; }
//! union-write

//# A write through an unnarrowed union whose members do not all declare a writable data member the value fits
type Plain = { kind: "plain"; x: number };
type Text = { kind: "text"; x: string };
function set(item: Plain | Text, value: number | string): void { item.x = value; }
set({ kind: "plain", x: 1 }, "s");
//! union-write

//# A write through an unnarrowed union whose members do not all declare a writable data member the value fits
/** @library sample.kernel
 * @version 2
 * @grants model
 * @namespace Sample */
export interface IPart { readonly id: string; name: string; }
/** @library sample.run
 * @grants run log
 * @namespace Sample */
export interface IRun {
    readonly first: IPart;
    readonly second: IPart;
    note(text: string): void;
}
class Local { name = ''; }
function f(value: IPart | Local): void { [value.name] = ['x']; }
//! union-write

//# writes the member the object holds
class A { x = 1; } interface B { x: number; readonly b: string }
function set(u: A | B, v: number): void { u.x = v; }
const a = new A(); const b: B = { x: 2, b: "b" };
set(a, 5); set(b, 6);
console.log(a.x); console.log(b.x);
//= 5
//= 6

//# The object and then the value are evaluated once
class A { x = 1; } class B { x = 2; }
const a = new A();
function object(): A | B { console.log("object"); return a; }
function value(): number { console.log("value"); return 4; }
object().x = value();
console.log(a.x);
//= object
//= value
//= 4

//# a compound assignment, an increment and a logical assignment read and write the member of the object that the union holds
interface A { readonly kind: "a"; x: number }
interface B { readonly kind: "b"; x: number | undefined }
class C { x = 5; }
function add(u: A | C): number { u.x += 1; u.x++; return (u.x *= 2) + u.x--; }
const a: A = { kind: "a", x: 1 }, c = new C();
console.log(add(a), add(c), a.x, c.x);
function fill(u: A | B): number { return u.x ??= 4; }
const b: B = { kind: "b", x: undefined };
console.log(fill(a), fill(b), b.x);
let calls = 0;
const next = (): A | C => { calls++; return a; };
next().x += 3;
console.log(calls, a.x);
//= 12 28 5 13
//= 5 4 4
//= 1 8

//# the result of a compound assignment has to fit every member
class A { x: number = 1; } class B { x: string = "s"; }
function g(u: A | B): void { u.x += "1"; }
//! union-write

//# a write through a union calls the setter of the object
class A { x = 1; }
class B { #v = 2; get x(): number { return this.#v; } set x(v: number) { this.#v = v * 10; } }
class G<T> { #v = 0; constructor(readonly t: T) {} get x(): number { return this.#v; } set x(v: number) { this.#v = v + 1; } }
function set(u: A | B | G<string>): number { u.x = 5; u.x += 1; return u.x; }
console.log(set(new A()), set(new B()), set(new G("")));
//= 6 510 8

//# writing a common array value through a union updates either receiver
class A { xs: number[] = []; } class B { xs: (number | string)[] = []; }
function g(u: A | B): void { u.xs = [1]; }
const a = new A(), b = new B(); g(a); g(b); console.log(a.xs.length, b.xs.length);
//= 1 1

//# a field can infer its type from a constructor assignment
class C { value; constructor() { this.value = 42; } }
console.log(new C().value);
//= 42

//# member 'value' implicitly has an 'any' type
function make() { class C { value; } return new C(); } make();
//! TS7008

//# readonly member view, class and interface arms keep the original object
class Count { n = 3; }
class Blank { blank = true; }
interface Label { readonly label: string | number; }
class Word { label = "word"; }
interface Wrapped { readonly value: Count | Blank | Label; }
class Counted implements Wrapped { readonly value = new Count(); }
class Named implements Wrapped { readonly value = new Word(); }
function show(box: Wrapped, expected: object): void {
    const value = box.value;
    const name = value instanceof Count ? String(value.n)
        : value instanceof Blank ? String(value.blank) : String(value.label);
    console.log(name, value === expected);
}
const a = new Counted();
const b = new Named();
show(a, a.value);
show(b, b.value);
//= 3 true
//= word true

//# where that member declares `k` optional, has it present
interface A { readonly kind: "a"; readonly k?: number } interface B { readonly kind: "b" }
function has(u: A | B): boolean { return "k" in u; }
console.log(has({ kind: "a", k: 1 })); console.log(has({ kind: "a" })); console.log(has({ kind: "b" }));
//= true
//= false
//= false

//# level 3 where the members of the union are held alike, the object says which of the names it has
for (const o of [{ elm: { p: 1 } }, { fir: { q: 1 } }]) console.log("elm" in o, "fir" in o);
for (const o of [{ elm: [1] }, { fir: ["q"] }]) console.log("elm" in o ? "elm" : "fir");
type J = { a: { p: number }, b?: undefined }; type K = { a?: undefined, b: { q: number } };
const z: (J | K)[] = [{ a: { p: 1 } }, { b: { q: 1 } }, { a: { p: 3 }, b: undefined }]; for (const o of z) console.log("a" in o, "b" in o);
const j: { a: { p: number } | undefined } = { a: undefined }; const both: ({ a: { p: number } | undefined } | { a?: { p: number } })[] = [j]; console.log("a" in both[0]);
//= true false
//= false true
//= elm
//= fir
//= true false
//= false true
//= true true
//= true

//# `"length" in x` is true of an array
interface B { readonly b: number }
function has(x: number[] | B): boolean { return "length" in x; }
console.log(has([1])); console.log(has({ b: 1 }));
//= true
//= false

//# a shared required field can be read through a named union
type U = { a: number; b?: string } | { a: number; c?: boolean }; const u: U = { a: 1 }; console.log(u.a);
//= 1

//# accepted forms, object literals with different members share an array
const rows = [{ foo: 0, m() { return 7; } }, { bar: 1 }];
console.log(rows.length);
//= 2

//# level 3 representation join, literals of different members share their inferred union
const rows = [{ foo: 0 }, { bar: 1 }];
console.log(rows[0].foo, rows[1].bar, rows[0].bar);
for (const row of rows) console.log(row.foo ?? "none", row.bar ?? "none");
rows.push({ foo: 5 });
console.log(rows.length, rows[2].foo);
const partial = [{ id: 1 }, { id: 2, note: "n" }];
console.log(partial[1].note, partial[0].note === undefined);
function pick(first: boolean) { if (first) return { a: 1 }; return { b: "x" }; }
console.log(pick(true).a, pick(false).b, pick(true).b);
const choose = (first: boolean) => first ? { a: 1 } : { b: 2 };
console.log(choose(false).b);
const table = { rows: [{ id: 1, tags: [{ k: "t" }, { v: 2 }] }, { id: 2, sub: { y: "s" } }], size: 2 };
console.log(table.rows[0].tags?.[1].v, table.rows[1].sub?.y);
const three = [{ a: 1 }, { b: "x" }, {}];
console.log(three[1].b, three[2].a);
//= 0 1 undefined
//= 0 none
//= none 1
//= 3 5
//= n true
//= 1 x undefined
//= 2
//= 2 s
//= x undefined

//# `{ kind: "circle", r: 2 }` where `Shape` is expected is a circle, its omitted optional members absent
interface Circle { readonly kind: "circle"; readonly r: number; readonly label?: string }
interface Square { readonly kind: "square"; readonly side: number }
type Shape = Circle | Square;

const s: Shape = { kind: "circle", r: 2 };
function show(x: Shape): void { if (x.kind === "circle") { console.log(x.r); console.log(x.label); } }
show(s);
//= 2
//= undefined

//# This includes a conditional branch when the checker resolves the union from the other branch, through parentheses and `as const`
interface Circle { readonly kind: "circle"; readonly r: number; readonly label?: string }
interface Square { readonly kind: "square"; readonly side: number }
type Shape = Circle | Square;

function pick(s: Shape, own: boolean) { return own ? s : ({ kind: "circle", r: 2 } as const); }
const square: Shape = { kind: "square", side: 1 };
console.log(pick(square, false).kind); console.log(pick(square, true).kind);
//= circle
//= square

//# a shared required field can be read through an inline union
const u: { a: number; b?: string } | { a: number; c?: boolean } = { a: 1 };
console.log(u.a);
//= 1

//# the elements of a spread enter a union as the members that they fit, and stay the same objects
class Disc { r = 1; } class Bar { s = 2; }
type Part = { r: number } | { s: number };
const shown = (p: Part) => "r" in p ? "r" + p.r : "s" + p.s;
function show(...parts: Part[]): string { return parts.map(shown).join(); }
function pair(a: Part, b?: Part): string { return shown(a) + (b === undefined ? "" : shown(b)); }
const discs = [new Disc(), new Disc()], both: (Disc | Bar)[] = [new Disc(), new Bar()];
const fixed: [Bar, Disc] = [new Bar(), new Disc()];
console.log(show(...discs), show(new Bar(), ...discs), show(...both), pair(...fixed));
function set(...parts: Part[]): void { for (const p of parts) if ("r" in p) p.r = 9; parts.push({ s: 0 }); }
set(...discs);
console.log(discs.length, discs[0].r);
//= r1,r1 s2,r1,r1 r1,s2 s2r1
//= 2 9

//# level 3 elements that are copied into an array, a Set, a Map or a generator of the union enter it in the same way
class Disc { r = 1; }
type Part = { r: number } | { s: number };
const discs = [new Disc()], named: [string, Disc][] = [["a", new Disc()]];
const isDisc = (p: Part) => "r" in p;
const list: Part[] = [...discs]; list.push(...discs);
console.log(list.map(isDisc).join(), Array.from<Part>(discs).map(isDisc).join());
for (const p of new Set<Part>(discs)) console.log(isDisc(p));
for (const p of new Map<string, Part>(named).values()) console.log(isDisc(p));
const record: Record<string, Part> = Object.fromEntries(named);
const held: Iterable<Part> = discs;
for (const p of held) console.log(isDisc(record.a), isDisc(p));
//= true,true true
//= true
//= true
//= true true

//# `yield*` of an array gives its elements as members of the union
class Disc { r = 1; }
type Part = { r: number } | { s: number };
const discs = [new Disc()];
function* parts(): Generator<Part> { yield* discs; }
for (const p of parts()) console.log("r" in p);
//= true

//# an instance of a generic class enters a union in a spread
class Box<T> { constructor(readonly r: T) {} }
type Part = { readonly r: number } | { readonly s: number };
function show(...parts: Part[]): void { for (const p of parts) console.log("r" in p ? p.r : p.s); }
const boxes = [new Box(1)];
show(...boxes, { s: 2 });
//= 1
//= 2

//# `new Disc(2)` where `Shape` is expected is a circle, and a narrowing to the circle finds it
interface Circle { readonly kind: "circle"; readonly r: number }
interface Square { readonly kind: "square"; readonly side: number }
type Shape = Circle | Square;

class Disc { readonly kind = "circle"; constructor(readonly r: number) {} }
const s: Shape = new Disc(2);
function size(x: Shape): number { return x.kind === "circle" ? x.r : 0; }
console.log(size(s));
//= 2

//# or of an object type that is not one of the union's members
interface Circle { readonly kind: "circle"; readonly r: number }
interface Square { readonly kind: "square"; readonly side: number }
type Shape = Circle | Square;

interface Named { readonly kind: "circle"; readonly r: number; readonly name: string }
const n: Named = { kind: "circle", r: 2, name: "n" };
const s: Shape = n;
function size(x: Shape): number { return x.kind === "circle" ? x.r : 0; }
console.log(size(s));
//= 2

//# level 3 structural types, a union enters a shape each of its members can be
class C { n = 1; }
class D { n = 2; }
class G<T> { constructor(public n: number, public held: T) {} }
interface N { n: number; }
interface P { n: number; p: string; }
function push(v: C | N): number { const out: N[] = []; out.push(v); out.unshift(v); return out[0].n + out.length; }
function keep(v: C | P): number {
    const set = new Set<N>(); const map = new Map<string, N>();
    set.add(v); map.set("k", v);
    return set.has(v) ? map.get("k")!.n : -1;
}
function build(v: C | D): N[] { const held: { v: N } = { v }; return [v, held.v]; }
function back(v: G<string> | D | undefined): N | undefined { return v; }
const c = new C();
const same: N = c as C | N;
console.log(push(new C()), push({ n: 5 }), keep(new C()), keep({ n: 6, p: "" }));
console.log(build(new D()).map(x => x.n).join(), back(new G(7, "g"))?.n, back(new D())?.n, back(undefined) === undefined, same === c);
//= 3 7 1 6
//= 2,2 7 2 true true

//# A value of a union of object types … enters an object type when each type it may have does
interface Named { readonly name: string }
interface A { readonly name: string; readonly a: number } interface B { readonly name: string; readonly b: number }
function show(n: Named): Named { console.log(n.name); return n; }
function pass(u: A | B): Named { return show(u); }
const a: A = { name: "a", a: 1 };
const back = pass(a); pass({ name: "b", b: 1 });
const same: unknown = back; const first: unknown = a;
console.log(same === first);
//= a
//= b
//= true

//# or of a type parameter bounded by one or more
interface Named { readonly name: string }
interface A { readonly name: string; readonly a: number }
function show(n: Named): string { return n.name; }
function pass<T extends A>(t: T): string { return show(t); }
console.log(pass({ name: "a", a: 1 }));
//= a

//# `Result<number, never>` is its `ok` member alone
type Result<T, E> = { readonly ok: true; readonly value: T } | { readonly ok: false; readonly error: E };
const r: Result<number, never> = { ok: true, value: 1 };
console.log(r.value);
//= 1

//# A value of type unknown is used only after a narrowing or a checked assertion, but for asking whether it is there and writing its text
function f(u: unknown): void { const xs = [...u]; }
//! TS2488

//# Holds every value
const xs: unknown[] = [{ a: 1 }, 1, true, "s", undefined, () => 1];
for (const x of xs) { console.log(typeof x); }
//= object
//= number
//= boolean
//= string
//= undefined
//= function

//# a reference as it is
class C {} const c = new C(); const u: unknown = c;
console.log(u === c);
//= true

//# level 3 through a checked assertion to any type a run-time test can establish in full
const u: unknown = "text";
const n = u as number;
console.log(n);
//^ trap TypeMismatch: main.ts:2:11: expected a value of type number

//# console.error displays a Function argument
function f(x: Function): void { console.error(x); }
const held: Function = () => 1; f(held); console.log(held);
//= [Function]

//# globalThis.console.error displays a Function argument
function print(x: Function) { globalThis.console.error(x); }
const held: Function = () => 1; print(held); globalThis.console.log(held);
//= [Function]

//# compile a raw template accepts a Function parameter in its declaration
function f(x: Function): string { return String.raw`${x}`; }

//# a readonly member declared with a union that has an object type in place of a class
interface Label { readonly label: string | number; }
class Word { label = "word"; }
interface Wide { readonly v: Label | number; }
class Narrow implements Wide { v: Word | number = 1; }
function use(value: Wide): string { const v = value.v; return typeof v === "number" ? `number ${v}` : `label ${v.label}`; }
const narrow = new Narrow();
console.log(use(narrow));
narrow.v = new Word();
const wide: Wide = narrow;
console.log(use(narrow), wide.v === narrow.v);
//= number 1
//= label word true

//# such a member where each class has an object type of the union, which may be absent
interface A { readonly kind: "a"; readonly n: number | string }
interface B { readonly kind: "b"; readonly m: number | string }
class CA { readonly kind = "a"; n = 1; }
class CB { readonly kind = "b"; m = 2; }
interface Wide { readonly v: A | B | boolean | undefined }
class Narrow { v: CA | CB | boolean | undefined = undefined; }
function use(value: Wide): string {
    const v = value.v;
    return typeof v !== "object" ? `${v}` : v.kind === "a" ? `a${v.n}` : `b${v.m}`;
}
const narrow = new Narrow();
const seen = [use(narrow)];
for (const next of [true, new CA(), new CB()]) { narrow.v = next; seen.push(use(narrow)); }
console.log(seen.join(" "));
//= undefined true a1 b2

//# level 2 Refused for exposing a class accessor as a data property — such a member with one object type in place of two classes, through a getter and below another member
interface Label { readonly label: string | number }
class Word { constructor(readonly label: string) {} }
class Num { constructor(readonly label: number) {} }
interface Wide { readonly inner: { readonly v: Label } }
class Narrow { private reads = 0; get v(): Word | Num { this.reads++; return this.reads === 1 ? new Word("w") : new Num(this.reads); } }
class Outer { inner = new Narrow(); }
const wide: Wide = new Outer();
console.log(wide.inner.v.label, wide.inner.v.label);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Outer' and the destination is 'Wide' at 'inner.v'. Declare the accessor in the exposed type.

//# a nested readonly union can expose a narrower field
interface A { readonly a: number | string }
interface B { readonly a: number | boolean }
class CA { a = 1; }
class Narrow { v: CA | string = "s"; }
const wide: { readonly v: A | B | string } = new Narrow();
console.log(wide.v);
//= s

//# a readonly callback can produce a narrower primitive result
interface Label { readonly label: string | number; }
class Word { label = "word"; }
interface Wide { readonly v: () => number | string; }
class Narrow implements Wide { v: () => number = () => 1; }
function use(value: Wide): void { console.log(value.v()); }
use(new Narrow());
//= 1

//# Holds any function or class
class C {}
const f: Function = () => 1; const c: Function = C;
console.log(typeof f); console.log(typeof c);
//= function
//= function

//# It can be stored, passed, compared and tested with `typeof`
const f = (): number => 1;
const fs: Function[] = [f];
function pass(g: Function): Function { return g; }
console.log(pass(f) === f); console.log(fs[0] === pass(f)); console.log(typeof pass(f));
//= true
//= true
//= function

//# an anonymous function with a Function annotation keeps its display
const f: Function = () => 1;
console.log(f);
//= [Function]

//# level 4 a filter cannot invent a dictionary view without testing the element
function is(u: object): u is Record<string, number> { return true; }
const xs:object[]=[{x:'a'}]; console.log(xs.filter(is).length);
//! Narrowing filtered elements without testing them is not in Caldril at level 4. Test the element with typeof, instanceof or a discriminant comparison.

//# an assertion or predicate cannot change a nested object or {} type on the evidence of its erased carrier
class Box<T> { constructor(public value:T) {} } function read(x: Box<{}>): Box<object> { return x as Box<object>; }
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Box<{}>' and the destination is 'Box<object>' at 'value'. Use a readonly view with stable member types.

//# level 4 an empty structural type cannot be assumed to exclude primitives
function read(x: {}): object { return x; }
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.

//# `object` holds non-primitive values, including ordinary functions
class C {}
const xs: object[] = [{ a: 1 }, new C(), [1], () => 1];
for (const x of xs) { console.log(typeof x); }
//= object
//= object
//= object
//= function

//# `{}` holds every represented non-nullish value
const xs: {}[] = [{ a: 1 }, 1, "s", true, () => 1];
for (const x of xs) { console.log(typeof x); }
//= object
//= number
//= string
//= boolean
//= function

//# level 3 An explicit assertion from `{}` to `object` accepts an object or function and traps on a primitive
const n: {} = 1;
console.log(typeof (n as object));
//^ trap TypeMismatch: main.ts:2:21: expected a value of type object

//# level 4 an object spread cannot copy undeclared fields
function f(o: object): void { const c = { ...o }; }
f({ a: 1 });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# level 4 object rest cannot copy undeclared fields
function f(o: object): void { const { ...rest } = o; }
f({ a: 1 });
//! Copying properties missing from the declared type is not in Caldril at level 4. Copy each intended field explicitly or declare all the source properties.

//# alone arrays …, unions, nullable values, generic instances, `Map` and `Set`, promises, type parameters
class Box<T> { constructor(readonly v: T) {} }
interface O<T> { a: number[]; u: number | string; n: string | null; b: Box<number>; m: Map<string, number>; s: Set<number>; p: Promise<number>; t: T }
const o: O<string> = { a: [1], u: "s", n: null, b: new Box(2), m: new Map([["a", 1]]), s: new Set([1]), p: Promise.resolve(3), t: "t" };
console.log(o.a.length); console.log(o.u); console.log(o.n); console.log(o.b.v); console.log(o.m.size); console.log(o.s.size); console.log(await o.p); console.log(o.t);
//= 1
//= s
//= null
//= 2
//= 1
//= 1
//= 3
//= t

//# the same array: a push through the member is seen by every reader
const xs = [1]; const o: { a: number[] } = { a: xs };
o.a.push(2);
console.log(xs.length);
//= 2

//# level 3 A spread adapts the function that a member holds
type Wide = (x: number | string) => boolean;
type Narrow = (x: number) => boolean;
const f: Wide = x => typeof x === 'number';
const over = (s: { p?: Wide }, d: { p: Narrow }): { p: Narrow } => ({ ...d, ...s });
const d = { p: (x: number): boolean => x > 5 };
console.log(over({}, d).p(1), over({ p: f }, d).p(1), over({}, d).p === d.p, over({ p: f }, d).p === f);
const copy = (s: { p?: Wide }): { p?: Narrow } => ({ ...s });
console.log("p" in copy({}), copy({}).p === undefined, copy({ p: f }).p?.(1));
//= false true true true
//= false true true

//# A function that takes a wider parameter is a Map's value
type Narrow = (x: number) => boolean;
const f = (x: number | string): boolean => typeof x === 'number';
const m = new Map<string, Narrow>([['a', f]]);
console.log(m.get('a')?.(1), m.get('a') === f);
//= true true

//# level 3 A union source is refused only when none of its members could pass
function f(x: number[] | (number | string)[] | string): number { return (x as (number | string)[]).length; }
const ys: (number | string)[] = ["a"];
console.log(f(ys));
//= 1

//# level 3 as in `rows.map(r => [...r])`
const rows: readonly (readonly number[])[] = [[1]];
const copy: number[][] = rows.map(r => [...r]);
copy[0]!.push(2);
console.log(rows[0]!.length);
//= 1

//# Two object types with the same members, modifiers and types are one type: an array of one is an array of the other
interface A { x: number; readonly y?: string } type B = { x: number; readonly y?: string };
const as: A[] = [{ x: 1 }];
const bs: B[] = as;
bs.push({ x: 2 });
console.log(as.length);
//= 2

//# observing the length through an array with a readonly element view
interface A { x: number } interface B { readonly x: number }
const as: A[] = [{ x: 1 }];
const bs: B[] = as;
console.log(bs.length);
//= 1

//# A checked assertion is outside the profile when no value of the source type can have the run-time representation the target needs
class First { a = 2; }
class Second { a = 3; }
class Sized { readonly length: number = 1; }
class Cell<T> { constructor(public a: T) {} }
class OtherCell<T> { constructor(public a: T) {} }
class Marker<T> { a = 2; }
function check(value: First[] | string): void { const result = value as readonly { a: number }[]; }
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# A checked assertion is outside the profile when no value of the source type can have the run-time representation the target needs
class First { a = 2; }
class Second { a = 3; }
class Sized { readonly length: number = 1; }
class Cell<T> { constructor(public a: T) {} }
class OtherCell<T> { constructor(public a: T) {} }
class Marker<T> { a = 2; }
function check(value: Marker<number> | string): void { const result = value as Marker<string>; }
//! Asserting a narrower object type is not in Caldril at level 4. Check the discriminant before using the narrower type.

//# a function in a fresh array literal is adapted to the required element type
const f = (x: number | string): number => 1;
const list: ((x: number) => number | string)[] = [f];
console.log(list[0]!(1));
//= 1

//# `[]` where `readonly number[]` is expected is an empty `number[]`
const xs: readonly number[] = [];
console.log(xs.length);
function f(ys: readonly number[] = []): number { return [...ys, 1].length; }
console.log(f());
//= 0
//= 1

//# `shape instanceof Polygon` on a value of an interface type narrows it to the class: the value is its instance
interface Shape { readonly name: string }
class Polygon implements Shape { readonly name = "p"; constructor(readonly sides: number) {} }
const p = new Polygon(3); const shape: Shape = p;
if (shape instanceof Polygon) { console.log(shape === p); console.log(shape.sides); }
//= true
//= 3

//# A method returning `this` (declared or inferred) returns its receiver
class C { declared(): this { return this; } inferred() { return this; } }
const c = new C();
console.log(c.declared() === c); console.log(c.inferred() === c);
//= true
//= true

//# a call on an instance of a derived class gives that class
class C { self(): this { return this; } }
class D extends C { readonly seven = 7; }
console.log(new D().self().seven);
//= 7

//# typeof, a comparison with an absent value and a return each narrow a union
function text(x: number | string | boolean | null | undefined): string {
  if (x === undefined) return "undefined";
  if (x === null) return "null";
  if (typeof x === "string") return x.toUpperCase();
  if (typeof x === "number") return (x + 1).toString();
  return x ? "yes" : "no";
}
console.log(text(undefined), text(null), text("a"), text(1), text(true));
//= undefined null A 2 yes

//# a condition narrows an object that may be absent, and an assignment narrows a variable
interface Named { name: string }
const name = (n: Named | undefined): string => n ? n.name : "none";
let y: number | string = 1;
const sum = y + 1;
y = "abc";
console.log(name({ name: "" }) === "", name(undefined), sum, y.length);
//= true none 2 3

//# level 4 An intermediate view that hides a field cannot guarantee its type when recovered
// spec: CMP-HIL-006(1,12)
interface Wide { c: number; a: number }
interface Mid { c: number }
interface Narrow { c: number; readonly a?: number }
const wide: Wide = { c: 2, a: 1 };
const full: Mid = wide;
const bare: Mid = { c: 2 };
const one: Narrow = full, two: Narrow = bare;
console.log(one.a, two.a);
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Mid' and the destination is 'Narrow' at 'a'. Use a readonly view with stable member types.
//! Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Mid' and the destination is 'Narrow' at 'a'. Use a readonly view with stable member types.

//# level 4 Preserve optional fields through an intermediate type that lists them
// spec: CMP-HIL-006(1,12)
interface Wide { c: number; a: number }
interface Mid { c: number; readonly a?: number }
interface Narrow { c: number; readonly a?: number }
const wide: Wide = { c: 2, a: 1 };
const full: Mid = wide;
const bare: Mid = { c: 2 };
const one: Narrow = full, two: Narrow = bare;
console.log(one.a, two.a);
//= 1 undefined

//# a method without a result is called on a union of classes as a statement
class A { m(): void { console.log("a"); } }
class B { m(): void { console.log("b"); } }
function run(x: A | B): void { x.m(); }
run(new A());
run(new B());
//= a
//= b

//# object spread, a member that a later one replaces keeps its own type
type T = { b: number | string };
const later: T[] = [1].map(q => ({ ...{ b: "r" }, b: q }));
const text: T[] = [1].map(q => ({ ...{ b: 2 }, ...{ b: "s" } }));
const absent: { b: string | null }[] = [1].map(q => ({ ...{ b: "r" }, b: null }));
let calls = 0;
const called = (): string => { calls++; return "r"; };
const inferred = [1].map(q => ({ ...{ b: called(), c: 4 }, b: { d: [q] } }));
const deep: { o: T }[] = [1].map(q => ({ o: { ...{ ...{ b: "r" } }, b: q } }));
const checked: T[] = [1].flatMap(q => [{ ...({ b: "r" } satisfies T), b: q }]);
const pairs: Record<string, T> = Object.fromEntries(["a"].map(q => [q, { ...{ b: "r" }, b: 6 }]));
console.log(later[0]!.b === 1, text[0]!.b, absent[0]!.b === null, inferred[0]!.b.d[0]! + inferred[0]!.c, calls);
console.log(deep[0]!.o.b, checked[0]!.b, pairs["a"]!.b);
//= true s true 5 1
//= 1 1 6

//# alone A variable of an interface without members holds what one of type `{}` holds
interface Marker {}
interface Tagged extends Marker { t: string }
interface Box<T> {}
class A implements Marker { n = 1 }
const xs: Marker[] = [new A(), "s", 3];
for (const x of xs) console.log(x instanceof A ? x.n : typeof x);
function widen(x: Tagged): Marker { return x; }
const e: Marker = {}; const b: Box<number> = 1; const y: Marker | null = null;
const m = new Map<string, Marker>([["a", 1]]);
console.log(typeof widen({ t: "q" }), e === e, typeof b, y, m.size);
//= 1
//= string
//= number
//= object true number null 1

//# A variable of an interface without members does not hold null
interface Marker {}
const e: Marker = null;
//! TS2322

//# a tested member that the classes and types of a union declare at different types
class A { v = 1; }
class B { v = "ab"; }
class N { v: string | null = null; }
interface S { v: number; s: string }
interface T { v: string; t: number }
const f = (w: A | B): number => typeof w.v === "string" ? w.v.length : w.v + 10;
const g = (w: A | B): number => typeof w["v"] === "string" ? w["v"].length : w["v"] + 10;
const h = (w: S | T): number => { if (typeof w.v === "number") return w.v; return w.v.length; };
const k = (w: A | N | undefined): string => typeof w?.v === "number" ? w.v.toFixed(1) : w?.v ?? "none";
const both = (w: A | B): string => { if (typeof w.v === "string") return w.v.toUpperCase(); return `${w.v + 1}`; };
console.log(f(new A()), f(new B()), g(new A()), g(new B()), h({ v: 5, s: "" }), h({ v: "abc", t: 1 }));
console.log(k(new A()), k(new N()), k(undefined), both(new B()));
//= 11 2 11 2 5 3
//= 1.0 none none AB

//# a name that is a method in one member of a union and a field or getter in another gives the function that the object has
// spec: CMP-HIL-014(1)
class Method { x = 5; f(n: number): number { return this.x + n; } }
class Field { f: (n: number) => number = n => 7 * n; }
class Getter { get f(): (n: number) => number { return n => 9 * n; } }
interface Shown { readonly f: (n: number) => number; readonly s: string }
type Any = Method | Field | Getter | Shown;
const read = (u: Any) => u.f, taken = (u: Any) => { const { f } = u; return f; };
const field = new Field(), shown: Shown = { f: n => -n, s: "s" };
function invoke(f: (n: number) => number): number | string {
    try { return f(1); }
    catch (e) { if (e instanceof TypeError) return "TypeError"; throw e; }
}
console.log(invoke(read(new Method())), read(field)(2), read(new Getter())(3), read(shown)(4));
console.log(invoke(taken(new Method())), [1, 2].map(read(field)).join(), read(field) === field.f);
const before = read(field);
field.f = () => 0;
console.log(before(1), read(field)(1));
//= TypeError 14 27 -4
//= TypeError 7,14 true
//= 7 0

//# reading a union member preserves a method or a data property
class Method { f(): number { return 5; } }
class Count { f = 1; }
const read = (u: Method | Count) => u.f;
console.log(typeof read(new Method()), read(new Count()));
//= function 1

//# an instance joined with a literal, and an overloaded method for a member of a union
class Cat { name = "c"; meow(): string { return "m"; } }
function name(cat: Cat | undefined, alt: string): string { const v = cat ?? { name: alt }; const { name } = v; return name + ("meow" in v ? v.meow() : ""); }
console.log(name(undefined, "z"), name(new Cat(), "z"));
type Shape = { kind: "a"; run(n: number): number } | { kind: "b"; run(n: number, s: string): string };
class Impl { kind = "a" as const; run(n: number): number; run(n: number, by: number): number; run(n: number, by = 2): number { return n * by; } }
const s: Shape = new Impl(); if (s.kind === "a") console.log(s.run(4));
//= z cm
//= 8

//# level 2 Refused for asserting an object type without a distinguishing tag — an assertion of a union to one of its members, where the program makes another too
type A = { k: "a"; s: string }; type B = { k: "b"; l: number[] }; type U = A | B; const b: U = { k: "b", l: [] }; const a: U = { k: "a", s: "x" }; const l: U[] = [a, b]; const f = (u: U | undefined) => (u as A).s; console.log(f(a), (l[0] as A).s, (l[0]! as A).s, (l[0] as { s: string }).s, (l.find(x => x.k === "b") as B).l.length); const m = new Map<string, U>([["a", a]]); console.log((m.get("a") as A).s, (m.get("q") as A | undefined)?.s);
//! Asserting an object type without a distinguishing tag is not in Caldril at level 2. Declare a discriminant and check it first.

//# level 3 an assertion of a type parameter, of classes and of a union to what each member is
type A = { k: "a"; s: string }; type B = { k: "b"; l: number[] }; type U = A | B; const b: U = { k: "b", l: [] }; const a: U = { k: "a", s: "x" }; const l: U[] = [a, b]; function f<T extends U>(u: T): string { return (u as A).s; } console.log(f(a), (b as { k: string }).k); class P { p = 1; } class Q { q = 2; } const g = (x: P | Q) => (x as { q: number }).q; console.log(g(new Q())); const o: object = new P(); console.log((o as P).p);
//= x b
//= 2
//= 1

//# level 3 an assertion of a union to one of its members, of an object that is another
type A = { k: "a"; s: string }; type B = { k: "b"; l: number[] }; type U = A | B; const b: U = { k: "b", l: [] }; const a: U = { k: "a", s: "x" }; const l: U[] = [a, b]; const f = (u: U) => (u as A).s; console.log(f(a)); console.log(f(b));
//^ trap TypeMismatch: main.ts:1:192: expected a value of type A

//# level 3 a method of a string or of an object read as a value, `slice` of a string or an array, and `in` for a method of an error class
const read = (x: string | { at: () => string }): string => { const g = x.at; const { at } = x; return typeof g + " " + typeof at; };
console.log(read("ab"), read({ at: () => "z" }));
const cut = (x: string | number[]) => x.slice(1);
console.log(cut("ab"), cut([1, 2, 3]).length, cut([1, 2, 3])[1]);
class M extends Error { code(): number { return 1; } }
const o: object = new M(); console.log("code" in o, "cod" in o);
//= function function function function
//= b 2 3
//= true false

//# An assertion is refused where a member keeps a function that has another result type.
interface Entry<T> { readonly make: () => T; }
function read<T>(entry: Entry<unknown>): T { return (entry as Entry<T>).make(); }
console.log(read<number>({ make: () => 1 }));
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.

//# an array is not passed to a member that stores other elements in it, where another member returns nothing
class A { f(p: number[]): number { return p.length; } }
class B { f(p: (number | string)[]): void { p.push("x"); } }
const xs: number[] = [1];
function g(u: A | B): void { const r = u.f(xs); console.log(r); }
//! Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'number[]' and the destination is '(string | number)[]'. Write through the original type or make a separate copy.

//# level 2 Refused for exposing a class accessor as a data property — a getter or a method of an object's class is found by `in`, and a spread or a rest does not copy it
class Made { a = 1; get b(): string { return "g"; } } class Own { a = 1; b = "own"; } class Plain { a = 1; }
interface Seen { a: number; readonly b?: string }
for (const v of [new Made(), new Own(), new Plain()] as Seen[]) {
  const over = { b: "d", ...v }; const { a, ...rest } = v;
  console.log("b" in v, v.b, "b" in rest, rest.b, "b" in { ...v }, over.b);
}
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Made' and the destination is 'Seen' at 'b'. Declare the accessor in the exposed type.
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 2. The source type is 'Plain' and the destination is 'Seen'. Declare the optional member in the source type.

//# level 2 Refused for exposing a class accessor as a data property — a copy that must have the member stops where only the object's class has it
class Made { a = 1; get b(): string { return "g"; } }
const v: { a: number; readonly b: string } = new Made(); const copy = { ...v }; console.log(copy.b);
//! Exposing a class accessor as a data property is not in Caldril at level 2. The source type is 'Made' and the destination is '{ a: number; readonly b: string; }' at 'b'. Declare the accessor in the exposed type.

//# the objects of a list are told apart after the list that they were spread from has changed
const x = []; const y = []; y.push({ b: 2 }); x.push({ a: 1 });
x.push(...y); y.push({ c: 3 });
for (const o of x) console.log("b" in o, "a" in o);
const z = x;
for (const o of z) console.log("b" in o ? o.b : o.a);
//= false true
//= true false
//= 1
//= 2

//# level 3 the objects of a list are told apart where it changed before it was joined with another
const x = []; const y = []; y.push({ id: 2, b: "t" }); x.push({ id: 1, a: 1 }); x.push({ id: 3, b: "u" });
const z = [...x, ...y]; const w = x.concat(y);
console.log(z.map(o => "b" in o ? o.b : "no").join(), w.map(o => "b" in o ? 1 : 0).join());
//= no,u,t 0,1,1

//# members that a list's objects share are read by its second name after the list that it took them from has changed
const x = []; x.push({ id: 1, a: 1 }); const y = []; y.push({ id: 2, b: "t" }); x.push(...y); y.push({ id: 3, b: "u" });
const z = x; console.log(z.map(o => o.id).join());
//= 1,2

//# an object of another member type that is stored after a second name was given is not read as one without the member
const x = []; x.push({ a: 1 }); x.push({ a: 2, b: 3 }); const z = x; x.push({ a: 3, b: "s" });
console.log(z.map(o => "b" in o ? 1 : 0).join());
//! untyped-array-read

//# level 4 An assertion cannot validate arbitrary parsed fields or a hidden error code
// spec: CMP-HIL-006(1,9)
class Made { kind = "problem"; }
function parsed(text: string): object { const value: unknown = JSON.parse(text); if (typeof value === "object" && value !== null) return value; throw new Error(text); }
const isProblem = (value: unknown): boolean => typeof value === "object" && value !== null && (value as { kind?: unknown }).kind === "problem";
const given: unknown[] = [{ kind: "problem", status: 404 }, new Made(), { kind: null }, { status: 1 }, {}, [1], new Error("e"), JSON.parse('{"kind":"problem"}'), JSON.parse('{"a":1}'), "text", null];
console.log(given.map(value => isProblem(value) ? 1 : 0).join(""));
function title(body: object): string { const { title = "none", tags: list } = body as { readonly title?: unknown; readonly tags?: unknown }; return typeof title === "string" ? title + (Array.isArray(list) ? list.length : "-") : "bad"; }
console.log(title({ title: "a", tags: [1] }), title({}), title({ title: 3 }), title(parsed('{"title":"j","tags":[1,2]}')));
const show = (v: object): string => "name" in v && typeof v.name === "string" && "size" in v ? v.name.toUpperCase() + String(v.size) : "?";
console.log(show(parsed('{"name":"a","size":2}')), show({ name: "b", size: null }), show(parsed('{"name":null}')));
class Refused extends Error { code = "E1"; }
const code = (e: unknown): unknown => e instanceof Error ? (e as { code?: unknown }).code : (e as { readonly code?: unknown }).code;
console.log(code(new Refused("a")), code(new Error("b")), code(new TypeError("c")), code({ code: 7 }));
//! Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'object' and the destination is '{ readonly title?: unknown; readonly tags?: unknown; }'. Declare the optional member in the source type.
//! Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.
//! Accessing an object through `any` or `unknown` is not in Caldril at level 4. Check the fields and construct a typed object.

//# level 4 an assertion cannot give write access to an absent member
function mark(value: object): void { (value as { kind?: unknown }).kind = 1; }
mark({ kind: "a" });
//! Treating a readonly member as writable is not in Caldril at level 4. The source type is 'object' and the destination is '{ kind?: unknown; }' at 'kind'. Make a writable copy first.

//# level 2 Refused for accessing an object through `any` or `unknown` — a member that is read with `?.` through an assertion that says nothing
const kind = (value: unknown): unknown => (value as { kind?: unknown } | null | undefined)?.kind;
class C { kind(): void {} }
console.log(kind({ kind: "a" }), kind(null), kind(undefined), kind({ b: 1 }), kind(3), kind("text"), kind([1]), typeof kind(new C()));
const held = (value: object | null): boolean => (value as { kind?: unknown } | null)?.kind === "p"; console.log(held({ kind: "p" }), held(null));
//! Accessing an object through `any` or `unknown` is not in Caldril at level 2. Check the fields and construct a typed object.

//# level 3 a type guard of an object type on a value of a type parameter
interface Closes { close(): void }
class Door { close(): void { console.log("door"); } }
class Late { open = 1; }
function closes(v: unknown): v is Closes { return typeof v === "object" && v !== null && "close" in v; }
function shut<T>(v: T): void { if (closes(v)) v.close(); else console.log("none"); }
shut(new Door()); shut({ close(): void { console.log("made"); } }); shut(new Late()); shut(3);
//= door
//= made
//= none
//= none

//# alone a method that gives nothing where the type says `void | Promise<void>`
interface Ends { end(): void | Promise<void> }
class Now { end(): void { console.log("now"); } }
class Later { async end(): Promise<void> { console.log("later"); } }
class Holds<T> { constructor(private v: T) {} end(): void { console.log(this.v); } }
const ends: Ends[] = [new Now(), new Later(), new Holds("held"), { end(): void { console.log("made"); } }];
for (const one of ends) { const given = one.end(); console.log(given === undefined); await given; }
//= now
//= true
//= later
//= false
//= held
//= true
//= made
//= true

//# An object without members is written as {}
interface I {}
const i: I = {}, u: unknown = {}, o: object = {};
type E = { k: "a"; x: number } | { k: "b"; y: string };
const w: Omit<E, "k"> = {};
console.log({}, i, u, o, w, [{}], { a: {} }, new Map([["a", {}]]));
//= {} {} {} {} {} [{}] { a: {} } Map(1) { "a" => {} }

//# a Date can supply a matching method
const t: { getTime(): number } = new Date(5); console.log(t.getTime());
//= 5

//# level 4 a byte storage role cannot implement a structural interface
const t: { readonly byteLength: number } = new Uint8Array(3); console.log(t.byteLength);
//! = Caldril cannot yet compile a structural view of byte storage. Use the byte view directly or copy the required properties into a record.

//# copying a typed array length into a record preserves the structural contract
const bytes = new Uint8Array(3);
const t: { readonly byteLength: number } = { byteLength: bytes.byteLength }; console.log(t.byteLength);
//= 3

//# alone an instance of a generic class, an array and a promise's value are read through the wider object type of their place
class Box<T> { constructor(readonly x: T) {} }
type Wide = { readonly x: number | string };
const box = new Box(1);
const kept: { readonly p: Wide } = { p: box };
const later = await new Promise<Wide>(resolve => { resolve(box); });
console.log(kept.p.x, later.x);
//= 1 1

//# level 4 destructuring a promise result must handle a missing element
const d = new Date(0);
const [v] = await Promise.all<{ getTime(): number }>([d]);
console.log(v!.getTime());
//! Destructuring an item that might be absent is not in Caldril at level 4. Give the binding a default value, as in const [first = 0] = items.

//# A value of a T that can only be an object goes to object
class C { constructor(readonly n: number) {} }
const asked = <A extends object>(x: A): string => { const o: object = x; const s = new Set<object>([o]); return `${"k" in o} ${s.has(x)} ${o === x} ${o instanceof C ? o.n : typeof o}`; };
console.log(asked({ k: 1 }), asked(new C(3)));
const same = <A extends object>(x: A): boolean => { const o: object = x; return o === x && new WeakSet<object>([x]).has(o); };
console.log(same([1]), same(() => 1), same(new Map()), same(["a", 1] as const), same(new Error("e")));
interface Halt { readonly halted: true } const halts = (v: object): boolean => "halted" in v && v.halted === true; const h: Halt = { halted: true };
const ends = <A extends object>(x: A | Halt): string => halts(x) ? "halt" : "go"; console.log(ends<{ a: number }>({ a: 1 }), ends<{ a: number }>(h));
const maybe = <A extends object>(x?: A | null): object | undefined => x ?? undefined; console.log(maybe({}) === undefined, maybe() === undefined, maybe(null) === undefined);
const whole = <A extends {}>(x: A): {} => x; console.log(whole(1) === 1, whole("a") === "a", typeof whole(2n), typeof whole({}));
const bound = <A extends { id: number } | string[]>(x: A): object => x; console.log(Array.isArray(bound(["a"])), "id" in bound({ id: 1 }));
//= true true true object false true true 3
//= true true true true true
//= go halt
//= false true true
//= true true bigint object
//= true true
