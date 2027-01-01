//# [C.a, C.b] = [1, 2]
class Range {
  static low = 0;
  static high = 0;
  static set(a: number, b: number): void { [Range.low, Range.high] = a < b ? [a, b] : [b, a]; }
}
Range.set(9, 2);
console.log(Range.low, Range.high);
//= 2 9

//# new this() for a class with optional parameters
class Model {
  label(): string { return "model"; }
  static create(): Model { return new this(); }
}
class User extends Model {
  constructor(private name: string = "guest") { super(); }
  override label(): string { return `user ${this.name}`; }
}
console.log(Model.create().label(), User.create().label());
//= model user guest

//# this.table in a static method of a subclass
class Model {
  static table = "none";
  static query(): string { return `select * from ${this.table}`; }
}
class User extends Model { static override table = "users"; }
class Post extends Model { static override table = "posts"; }
console.log(User.query(), "|", Post.query());
//= select * from users | select * from posts

//# super in a static method above Array
class List extends Array<number> {
  static count(...items: number[]): number { return super.of(...items).length; }
}
console.log(List.count(4, 5, 6));
//= 3

//# A generic static method that uses this
class Registry {
  static prefix = "item";
  static tag<T>(value: T, show: (value: T) => string): string { return `${this.prefix}:${show(value)}`; }
}
class Users extends Registry { static override prefix = "user"; }
console.log(Registry.tag(1, (n) => `${n}`), Users.tag("Ann", (s) => s.toLowerCase()));
//= item:1 user:ann

//# A generic class's static method uses this
class Repository<T> {
  static table = "none";
  protected rows: T[] = [];
  static describe(): string { return `table ${this.table}`; }
}
class Names extends Repository<string> { static override table = "names"; }
console.log(Repository.describe(), Names.describe());
//= table none table names

//# A library's static methods that use this
import { report } from "Lib/lib.ts";
console.log(report());
//@ Lib/lib.ts
class Model {
  static table = "none";
  static query(): string { return `from ${this.table}`; }
}
class User extends Model { static override table = "users"; }
export function report(): string { return `${Model.query()}, ${User.query()}`; }
//= from none, from users

//# A static method that calls this.other()
class Model {
  static table(): string { return "none"; }
  static query(): string { return `from ${this.table()}`; }
}
class User extends Model {
  static override table(): string { return "users"; }
  static override query(): string { return `${super.query()} limit 1`; }
}
console.log(Model.query(), "|", User.query());
//= from none | from users limit 1

//# A library's generic class with overridden generic method
import { Bag, SortedBag } from "Lib/lib.ts";
const bags: Bag<number>[] = [new Bag([3, 1]), new SortedBag([3, 1])];
console.log(bags.map((bag) => bag.map((n) => `n${n}`).join("")).join(" "));
//@ Lib/lib.ts
export class Bag<T> {
  constructor(protected items: T[]) {}
  map<U>(change: (item: T) => U): U[] { return this.items.map((item) => change(item)); }
}
export class SortedBag<T> extends Bag<T> {
  override map<U>(change: (item: T) => U): U[] { return super.map(change).reverse(); }
}
//= n3n1 n1n3

//# A library's subclass that inherits a generic method
import { JsonStore, type Store } from "Lib/lib.ts";
const store: Store = new JsonStore();
console.log(store.put("a", [1, 2]), new JsonStore().name);
//@ Lib/lib.ts
export class Base { name = "store"; }
export class Store extends Base {
  put<T>(key: string, value: T): string { return `${key} kept`; }
}
export class JsonStore extends Store {
  override put<T>(key: string, value: T): string { return `${key} written, ${super.put(key, value)}`; }
}
//= a written, a kept store

//# A library's static create() through a derived class
import { Model } from "Lib/lib.ts";
class User extends Model { static override table = "users"; }
console.log(User.query(), "|", Model.query());
//@ Lib/lib.ts
export class Model {
  static table = "none";
  static query(): string { return `from ${this.table}`; }
}
//= from users | from none
