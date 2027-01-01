//# Reading a library object's [Symbol.iterator] uncalled
import { Words } from "Lib/lib.ts";
const words = new Words();
const start = words[Symbol.iterator];
const cursor = start();
console.log(cursor.next().value, [...words].length);
//@ Lib/lib.ts
export class Words {
  *[Symbol.iterator](): Generator<string> { yield "a"; yield "b"; }
}
//= a 2
