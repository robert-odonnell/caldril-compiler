//# alone module fixture, live diamond
import { count, token } from "./state.ts";
import { current, same, bump } from "./hub.ts";
const local = 10;
console.log(count, token === same, local);
bump();
console.log(count, current);
//@ hub.ts
export { count as current, token as same, bump } from "./state.ts";
//@ state.ts
const local = 3;
console.log("init");
export let count = local;
export const token = { value: 7 };
export function bump(): void { count++; }
//= init
//= 3 true 10
//= 4 4

//# alone module fixture, live diamond
import { count, token } from "Counter/state.ts";
import { current, same, bump } from "./hub.ts";
const local = 10;
console.log(count, token === same, local);
bump();
console.log(count, current);
//@ hub.ts
export { count as current, token as same, bump } from "Counter/state.ts";
//@ Counter/state.ts
const local = 3;
console.log("init");
export let count = local;
export const token = { value: 7 };
export function bump(): void { count++; }
//= init
//= 3 true 10
//= 4 4

//# A project without `main:` is a library.
import { add } from "Sums/add.ts";
console.log(add(1, 2));
//@ Sums/add.ts
export function add(a: number, b: number): number { return a + b; }
//= 3

//# alone A specifier names a file the project lists or a file of a project it references
import source './a';
//! TS18111
//! = The project lists the files main.ts.

//# alone A specifier names a file the project lists or a file of a project it references
import defer './a';
//! TS18117
//! = The project lists the files main.ts.

//# alone one ending in `.d.ts` names none
import { from } from "./gear.d.ts";
console.log(from);
//@ gear.ts
export const from = "gear";
//! note: The project lists the files main.ts, gear.ts.
//! TS2846

//# `"M/<scope>"` one of its files (`"Units/length.ts"` or `"Units/length"`
import { metre } from "Units/length.ts";
import { metre as again } from "Units/length";
console.log(metre, again);
//@ Units/length.ts
export const metre = 1;
//= 1 1

//# Five files of the runtime library need no reference: `"caldril:args"`, `"caldril:clock"`, …
import { get } from "caldril:args";
import { nowMs } from "caldril:clock";
import { write } from "caldril:console";
import { readAllText } from "caldril:fs";
import { encode } from "caldril:utf8";
function notGranted(): void { console.log(get(1), readAllText("a.txt")); }
console.log(nowMs() > 0);
write(encode("abc").length + "\n");
if (nowMs() < 0) notGranted();
//= true
//= 3

//# 'Label' cannot be used as a value because it was imported using 'import type'
import type { Label } from "./labels.ts";
function labelled(): { Label: string } { return { Label }; }
console.log(labelled().Label);
//@ labels.ts
export const Label = "horn";
export type Label = string;
//! TS1361

//# project, a shorthand property reads its variable
import { label } from "./labels.ts";
const name = "teeth";
class G { readonly spec: { name: string; n: number } = { name, n: 1 }; }
function named(): { name: string } { return { name }; }
function labelled(): { label: string } { return { label }; }
function captured(): () => { name: string } { const name = "local"; return () => ({ name }); }
const g = new G();
console.log(g.spec.name + " " + g.spec.n);
console.log(named().name);
console.log(labelled().label);
console.log(captured()().name);
//@ labels.ts
export const label = "horn";
//= teeth 1
//= teeth
//= horn
//= local

//# one named by neither gets no reference, no digest and no initialization edge
console.log("app");
//@ Loud/loud.ts
export const x = 1;
console.log("loud");
//= app

//# level 3 The module `Caldril.TypeScript.Runtime` is an implicit reference of every project, not listed in the manifest.
const m = new Map<string, number>([["a", 1]]);
console.log(m.get("a")!);
//= 1

//# alone a library of which only types are named is part of the program, but its files do not run
import type { X } from "Named/named.ts";
import { type Y } from "Named/other.ts";
function f(x: X | Y | null): boolean { return x === null; }
console.log("app", f(null));
//@ Named/named.ts
export class X {}
console.log("named");
//@ Named/other.ts
import "./named.ts";
export class Y {}
//= app true

//# alone of a library's files the ones run that the program imports, directly or through others, once each
import { a, twice } from "Parts/a.ts";
import { quiet } from "Parts/quiet.ts";
import { again } from "Parts/again.ts";
import type { C } from "Parts/never.ts";
const c: C | null = null;
console.log("app", a, twice(4), quiet, again, c);
//@ Parts/quiet.ts
export const quiet = [1, 2].length;
//@ Parts/base.ts
import { quiet } from "./quiet.ts";
export let base = quiet;
base += 10;
console.log("base", base);
//@ Parts/a.ts
import { base } from "./base.ts";
export const a = base + 1;
export function twice(n: number): number { return n * 2 + base; }
//@ Parts/again.ts
import { a } from "./a.ts";
export const again = a + 1;
//@ Parts/never.ts
import { a } from "./a.ts";
export class C {}
console.log("never", a);
//= base 12
//= app 13 20 2 14 null

//# level 3 alone and so through another library, and for a library's files on a cycle
import { mid } from "Middle/mid.ts";
import { odd } from "Low/odd.ts";
console.log("app", mid, odd(3));
//@ Low/low.ts
export const low = new Map<string, number>([["k", 7]]);
console.log("low");
//@ Low/unused.ts
import "./even.ts";
console.log("unused");
export const unused = 1;
//@ Low/odd.ts
import { even } from "./even.ts";
export function odd(n: number): boolean { return n === 0 ? false : even(n - 1); }
//@ Low/even.ts
import "./low.ts";
import { odd } from "./odd.ts";
export function even(n: number): boolean { return n === 0 ? true : odd(n - 1); }
console.log("even");
//@ Middle/mid.ts
import { low } from "Low/low.ts";
export const mid = low.get("k")!;
//@ Middle/unused.ts
import { unused } from "Low/unused.ts";
export const second = unused;
//= low
//= even
//= app 7 true

//# alone a library's file with `provide` runs in each program that the library is part of
import { Parts } from "Tokens/tokens.ts";
import "Plates/other.ts";
for (const part of providers(Parts)) console.log(part.create().name());
//@ Tokens/tokens.ts
export interface Part { name(): string }
export const Parts: Provision<Part> = Symbol("parts");
//@ Loud/loud.ts
console.log("loud");
export const names = new Map<string, string>([["p", "plate"]]);
//@ Plates/other.ts
export const other = 1;
//@ Plates/plate.ts
import { names } from "Loud/loud.ts";
import { Parts, type Part } from "Tokens/tokens.ts";
const all = names;
export class Plate implements Part { name(): string { return all.get("p") ?? "?"; } }
provide(Parts, Plate);
//= loud
//= plate

//# alone a library runs when it is imported for its effects
import "Effect/effect.ts";
console.log("app");
//@ Effect/effect.ts
export const x = 1;
console.log("effect");
//= effect
//= app

//# a path that ends in .js goes on to <path>.ts
import { from } from "./gear.js";
console.log(from);
//@ gear.js.ts
export const from = "gear.js.ts";
//= gear.js.ts

//# alone a specifier that fits two listed files is refused
import { size } from "./gear.js";
console.log(size);
//@ gear.ts
export const size = 1;
//@ gear.js.ts
export const size = 2;
//! ambiguous-module

//# alone and so is one that fits two files of a library
import { size } from "Units/gear";
console.log(size);
//@ Units/gear.ts
export const size = 1;
//@ Units/gear/index.ts
export const size = 2;
//! 'Units_0/gear' fits more than one file: 'Units_0/gear.ts' and 'Units_0/gear/index.ts'. Name the one that is meant, as in 'Units_0/gear.ts' or 'Units_0/gear/index.ts'.
//! ambiguous-module

//# alone and so where the library is there through another library only
import { Parts } from "Tokens/tokens.ts";
import { middle } from "Middle/middle.ts";
for (const part of providers(Parts)) console.log(part.create().name(), middle);
//@ Tokens/tokens.ts
export interface Part { name(): string }
export const Parts: Provision<Part> = Symbol("parts");
//@ Loud/loud.ts
console.log("loud");
export const names = new Map<string, string>([["p", "plate"]]);
//@ Plates/other.ts
export const other = 1;
//@ Plates/plate.ts
import { names } from "Loud/loud.ts";
import { Parts, type Part } from "Tokens/tokens.ts";
const all = names;
export class Plate implements Part { name(): string { return all.get("p") ?? "?"; } }
provide(Parts, Plate);
//@ Middle/middle.ts
import { other } from "Plates/other.ts";
export const middle = other + 1;
//= loud
//= plate 2

//# alone a file that the program file does not import runs nothing of a library
import "./used.ts";
console.log("app");
//@ used.ts
export const used = 1;
//@ idle.ts
import { loud } from "Loud/loud.ts";
export const idle = loud;
//@ Loud/loud.ts
console.log("loud");
export const loud = 1;
//= app

//# alone an error in a library's file ends the program before its own files run
import { loud } from "Loud/loud.ts";
console.log("app", loud);
//@ Loud/loud.ts
export const loud = 1;
throw new Error("stop here");
//^ trap Caldril.TypeScript.Runtime.Error: stop here
