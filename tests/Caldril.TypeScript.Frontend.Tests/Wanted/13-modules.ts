//# An overloaded function read from a module's object
import * as format from "./format.ts";
function use(tools: typeof format): string {
  const show = tools.show;
  return `${show(3)} ${show(true)}`;
}
console.log(use(format));
//@ format.ts
export function show(value: number): string;
export function show(value: boolean): string;
export function show(value: number | boolean): string { return `<${value}>`; }
//= <3> <true>

//# A library that exports a namespace
import { Colors } from "Lib/lib.ts";
console.log(Colors.red, Colors.mix("a", "b"));
//@ Lib/lib.ts
export namespace Colors {
  export const red = "#f00";
  export function mix(a: string, b: string): string { return `${a}+${b}`; }
}
//= #f00 a+b
