//# class B extends (A)
class Animal { name(): string { return "animal"; } }
class Dog extends (Animal) {
  override name(): string { return `dog, ${super.name()}`; }
}
console.log(new Dog().name());
//= dog, animal

//# A library filters by a class it gets
import { ofType } from "Lib/lib.ts";
class Circle { constructor(readonly radius: number) {} }
class Square { constructor(readonly side: number) {} }
const shapes: object[] = [new Circle(1), new Square(2), new Circle(3)];
console.log(ofType(shapes, Circle).map((circle) => circle.radius).join(" "));
//@ Lib/lib.ts
export function ofType<T>(items: readonly object[], kind: new (size: number) => T): T[] {
  const found: T[] = [];
  for (const item of items) if (item instanceof kind) found.push(item);
  return found;
}
//= 1 3

//# level 3 A computed default that later options may replace
function defaultHome(): string { return "/default"; }
function settings(options: { home?: string }): string {
  const all = {
    home: defaultHome(),
    name: "app",
    ...options,
  };
  return `${all.name} ${all.home}`;
}
console.log(settings({ home: "/root" }));
//= app /root

//# Reading T extends Record<string, number> by a key
function total<T extends Record<string, number>>(prices: T, names: string[]): number {
  let sum = 0;
  for (const name of names) sum += prices[name];
  return sum;
}
const prices: Record<string, number> = { tea: 3, milk: 1 };
console.log(total(prices, ["tea", "milk", "tea"]));
//= 7

//# Number of a text that may be absent
let reads = 0;
function read(): string | undefined { reads++; return reads === 1 ? undefined : "42"; }
console.log(Number.isNaN(Number(read())), Number(read()), reads);
//= true 42 2
