//# An array for an own interface with Symbol.iterator
interface Lines {
  [Symbol.iterator](): Iterator<string>;
}
function count(lines: Lines): number {
  let total = 0;
  for (const line of lines) total += line.length;
  return total;
}
console.log(count(["ab", "c"]), count(new Set(["d"])));
//= 3 1

//# Set<Iterable<number>> that takes arrays
const sources = new Set<Iterable<number>>();
sources.add([1, 2]).add(new Set([3]));
let total = 0;
for (const source of sources) for (const n of source) total += n;
console.log(sources.size, total);
//= 2 6

//# console passed as a logger
interface Logger { log(text: string): void }
class Service {
  constructor(private logger: Logger = console) {}
  start(): void { this.logger.log("started"); }
}
new Service().start();
new Service({ log: (text) => console.log(`[${text}]`) }).start();
//= started
//= [started]

//# A library exports const log = console
import { log } from "Lib/lib.ts";
log.log("ready");
//@ Lib/lib.ts
export const log = console;
//= ready

//# create called through globalThis
/** @library demo.host
 * @version 1
 * @grants clock
 * @namespace Demo */
export interface Clock { now(): number }
const clock = globalThis.create<Clock>();
console.log(clock.now() > 0);
//^ library demo.host is not registered

//# console.log of a class instance
class User {
  constructor(readonly name: string, public age: number) {}
}
const user = new User("Ann", 41);
console.log(user);
//= User { name: "Ann", age: 41 }

//# console.log(...items) with items it cannot print
class User { constructor(readonly name: string) {} }
const users = [new User("Ann"), new User("Bo")];
console.log(...users);
//= User { name: "Ann" } User { name: "Bo" }

//# console.log of a T in generic code
function trace<T>(label: string, value: T): T {
  console.log(label, value);
  return value;
}
console.log(trace("sum", 3) + 1, trace("name", "Ann"));
//= sum 3
//= name Ann
//= 4 Ann

//# console.log of an object with a method
const door = {
  name: "front",
  size: 2,
  open(): void {},
};
console.log(door);
//= { name: "front", size: 2, open: [Function] }

//# console.log of a function, class or promise
function load(): number { return 1; }
class User {}
console.log(load);
console.log(User);
console.log(Promise.resolve(1));
//= [Function]
//= [class User]
//= [Promise]

//# console.log of the result of match
const match = "width=12".match(/(\w+)=(\d+)/);
console.log(match);
console.log("none".match(/\d/));
//= ["width=12", "width", "12"]
//= null

//# An own class with the name console
import { demo } from "Lib/lib.ts";
console.log(demo());
//@ Lib/lib.ts
const lines: string[] = [];
class console {
  static log(text: string): void { lines.push(`<${text}>`); }
}
export function demo(): string {
  console.log("hidden");
  return lines.join("");
}
//= <hidden>
