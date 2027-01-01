//# alone isolate, a failure reaches the root with its message from each depth
function inner(): string { throw new Error("no such part"); }
function message(run: () => string): string {
    try { return run(); } catch (error) { return error instanceof Error ? error.message : "?"; }
}
console.log(message(() => runIsolated(() => inner())));
console.log(message(() => runIsolated(() => runIsolated(() => inner()), { grants: ["spawn"] })));
const refuse = (q: string): string => { throw new Error("refused: " + q); };
console.log(message(() => runIsolated(() => request("q"), { onRequest: refuse })));
console.log(runIsolated(() => message(() => request("q")) + ", seen by the child", { onRequest: refuse }));
//= no such part
//= no such part
//= refused: q
//= refused: q, seen by the child

//# isolate, a programs own request is its own
function request(n: number): string { return "mine " + n; }
console.log(request(1));
//= mine 1

//# alone isolate, calls in flight from different async functions get their own answers
async function call(name: string): Promise<string> {
    return name + ":" + runIsolated(() => request("1") + request("2"), { onRequest: q => name + q });
}
const both = await Promise.all([call("a"), call("b")]);
console.log(both.join(" "));
async function ask(n: number): Promise<string> { return request("" + n); }
async function several(): Promise<string> { return (await Promise.all([ask(1), ask(2), ask(3)])).join(" "); }
console.log(runIsolated(() => several(), { onRequest: q => "x:" + q }));
//= a:a1a2 b:b1b2
//= x:1 x:2 x:3

//# alone isolate, copies text numbers and booleans and starts with fresh module state
import { build, count } from "./part";
const name = "part";
let size = 2;
function later(): number { return size; }
function run(flag: boolean): string {
    return runIsolated(() => build(name, size, flag));
}
console.log(run(true));
size = later() + 1;
console.log(run(true));
console.log("main " + count());
//@ part.ts
let built = 0;
export function count(): number { return built; }
export function build(name: string, size: number, flag: boolean): string {
    built++;
    return `${name} ${size} ${flag} ${built}`;
}
//= part 2 true 1
//= part 3 true 1
//= main 0

//# isolate, limits end the child and not the caller
function spin(): string { let n = 0; while (n >= 0) n++; return ""; }
function grow(): string { const all: string[] = []; while (all.length >= 0) all.push("x".repeat(1000) + all.length); return ""; }
function stopped(run: () => string): string { try { return run(); } catch { return "stopped"; } }
console.log(stopped(() => runIsolated(() => spin(), { units: 100000 })));
console.log(stopped(() => runIsolated(() => grow(), { heapBytes: 1000000 })));
try { runIsolated(() => "", { units: 0.5 }); } catch (error) { console.log(error instanceof Error ? error.message : "?"); }
//= stopped
//= stopped
//= runIsolated: units must be an integer from 1 to 2147483647.

//# alone isolate, requests nest two deep and each reaches its own caller
function leaf(n: number): string { return "leaf[" + request("leaf wants " + n) + "]"; }
function middle(): string {
    const start = request("middle");
    return start + "[" + runIsolated(() => leaf(7), { onRequest: q => request(q) }) + "]";
}
function answer(text: string): string {
    console.log("root: " + text);
    return text === "middle" ? "middle" : "seven";
}
console.log(runIsolated(() => middle(), { grants: ["spawn"], onRequest: answer }));
//= root: middle
//= root: leaf wants 7
//= middle[leaf[seven]]

//# alone isolate, returns once a promise settles
async function piece(text: string): Promise<string> { await Promise.resolve(); return text; }
const first = "a";
console.log(runIsolated(async () => (await piece(first)) + "-" + (await piece("b"))));
try {
    runIsolated(async () => { await piece(""); throw new Error("late"); });
} catch (error) {
    console.log(error instanceof Error ? error.message : "?");
}
//= a-b
//= late

//# alone isolate, the program files top level code does not run in the child
import { early } from "./early";
console.log("once");
const size = 5;
function size2(): number { return size; }
function read(run: () => string): string {
    try { return run(); } catch (error) { return error instanceof Error && error.message.includes("'size'") ? "undefined-in-child" : "?"; }
}
console.log(runIsolated(() => "" + size) + " " + read(() => runIsolated(() => "" + size2())));
console.log(runIsolated(() => early, { onRequest: q => q }));
//@ early.ts
function ask(): string { try { return request("?"); } catch { return "nobody"; } }
export const early = ask();
//= once
//= 5 undefined-in-child
//= nobody

//# alone isolate, where nobody answers a request says so
function tried(): string {
    try { return request("anyone?"); } catch (error) { return error instanceof Error ? error.message : "?"; }
}
console.log(tried());
console.log(runIsolated(() => tried()));
//= request: nobody is answering. Only a function run by runIsolated with onRequest can ask its caller.
//= request: nobody is answering. Only a function run by runIsolated with onRequest can ask its caller.

//# alone `runIsolated(run, options?)` runs a function in an isolate of its own and returns its text.
function make(): string { return "made in a child"; }
console.log(runIsolated(() => make()));
console.log(runIsolated(() => "a", {}) === "a");
//= made in a child
//= true

//# alone `request(text)` asks the caller of such a function a question.
console.log(runIsolated(() => request("size"), { onRequest: q => "answer to " + q }));
//= answer to size

//# alone `run` is an arrow function or function expression written at the call.
const run = () => "a";
console.log(runIsolated(run));
//! isolated-function

//# alone `run` is an arrow function or function expression written at the call.
console.log(runIsolated(() => "arrow"), runIsolated(function () { return "expression"; }));
//= arrow expression

//# alone `runIsolated` returns the string once that settles
async function slow(): Promise<string> { await Promise.resolve(); return "b"; }
const text: string = runIsolated(async () => "a " + (await slow()));
console.log(text);
//= a b

//# alone runIsolated takes an arrow function or function expression written at the call, which captures only strings, numbers and booleans and assigns none …
function f(p: { a: string }): string { return runIsolated(() => p.a); } f({ a: "" });
//! = Caldril cannot yet compile capturing an object or function in an isolate. Use a top-level function and pass data as text.

//# alone runIsolated takes an arrow function or function expression written at the call, which captures only strings, numbers and booleans and assigns none …
class C { a = ""; m(): string { return runIsolated(() => this.a); } } new C().m();
//! = Caldril cannot yet compile capturing an object or function in an isolate. Use a top-level function and pass data as text.

//# alone It may capture only variables of type `string`, `number` and `boolean`, and has a copy of each, taken at the call.
const text = "a", flag = true;
let n = 1;
console.log(runIsolated(() => `${text} ${n} ${flag}`));
const child = runIsolated(() => { const first = `${text} ${n} ${flag}`; request("change it"); return first; }, { onRequest: q => { n = 2; return q; } });
console.log(child, n);
//= a 1 true
//= a 1 true 2

//# alone has a copy of each, taken at the call
let n = 1;
console.log(runIsolated(() => { request("change it"); return "" + n; }, { onRequest: q => { n = 2; return q; } }), n);
//= 1 2

//# alone It may call module functions.
function shout(text: string): string { return text + "!"; }
console.log(runIsolated(() => shout("a")));
//= a!

//# alone The program file's top-level code does not run there: a variable declared by it is captured like any other when `run` names it
console.log("once");
const size = 5;
console.log(runIsolated(() => "" + size));
//= once
//= 5

//# alone The options are an object literal written at the call: `grants`, `onRequest`, `heapBytes` and `units`, each optional.
console.log(runIsolated(() => request("a"), { grants: [], onRequest: q => q, heapBytes: 1000000, units: 1000000 }), runIsolated(() => "b", { units: 1000000 }));
//= a b

//# level 3 alone onRequest is any function that takes a string and gives one, or never returns
function message(run: () => string): string { try { return run(); } catch (e) { return e instanceof Error ? "caught " + e.message : "?"; } }
class Prefix { constructor(readonly text: string) {} answer(q: string): string { return this.text + q; } }
const prefix = new Prefix("p");
console.log(message(() => runIsolated(() => request("x"), { onRequest: q => { throw new Error(q); } })));
console.log(message(() => runIsolated(() => request("x"), { onRequest: () => { throw new Error("none"); } })));
console.log(runIsolated(() => { try { return request("x"); } catch { return "seen by the child"; } }, { onRequest: q => { throw new Error(q); } }));
console.log(runIsolated(() => request("x"), { onRequest: () => "y" }), runIsolated(() => request("x"), { onRequest: prefix.answer }));
console.log(runIsolated(() => request("x"), { onRequest: (q?: string) => q ?? "none" }), runIsolated(() => request("x"), { onRequest: (q: string | number) => "w" + q }));
//= caught x
//= caught none
//= seen by the child
//= y px
//= x wx

//# alone onRequest may not be absent
const answer: ((q: string) => string) | undefined = [1].length > 0 ? (q: string) => q : undefined;
console.log(runIsolated(() => request("x"), { onRequest: answer }));
//! isolated-options

//# alone The options are an object literal written at the call
const options = { units: 1000000 };
console.log(runIsolated(() => "a", options));
//! isolated-options

//# alone `grants` lists all the child holds.
function print(): string { console.log("from the child"); return "printed"; }
console.log(runIsolated(() => print(), { grants: ["console"] }));
try { console.log(runIsolated(() => print(), { grants: ["spawn"] })); } catch { console.log("refused"); }
//= from the child
//= printed
//= refused

//# alone `"console"`, `"fs"`, `"clock"`, `"args"` and `"spawn"` name the world services
console.log(runIsolated(() => "console", { grants: ["console"] }));
console.log(runIsolated(() => runIsolated(() => "spawn"), { grants: ["spawn"] }));
console.log("a");
//= console
//= spawn
//= a

//# alone Calling `runIsolated` needs the caller's own `spawn` grant
runIsolated(() => "a");
//^ trap GrantMissing

//# alone so a child needs `"spawn"` to run isolates in turn
console.log(runIsolated(() => runIsolated(() => "inner"), { grants: ["spawn"] }));
try { console.log(runIsolated(() => runIsolated(() => "inner"))); } catch { console.log("refused"); }
//= inner
//= refused

//# alone They nest to any depth.
function nest(depth: number): string {
    return depth === 0 ? "." : "[" + runIsolated(() => nest(depth - 1), { grants: ["spawn"], heapBytes: 4000000 * depth }) + "]";
}
console.log(nest(6));
//= [[[[[[.]]]]]]

//# `heapBytes` is the child's heap quota … and `units` its allowance of charged units
function grow(): string { const all: string[] = []; while (all.length >= 0) all.push("x".repeat(1000) + all.length); return ""; }
function spin(): string { let n = 0; while (n >= 0) n++; return ""; }
try { runIsolated(() => grow(), { heapBytes: 1000000 }); } catch { console.log("heap ended"); }
try { runIsolated(() => spin(), { units: 100000 }); } catch { console.log("units ended"); }
//= heap ended
//= units ended

//# alone Each is an integer from 1 to 2147483647; another value throws a `RangeError`.
for (const value of [0, 1.5, 2147483648]) {
    try { runIsolated(() => "", { heapBytes: value }); console.log("heap", value, "ran"); } catch (error) { console.log("heap", value, error instanceof RangeError); }
}
for (const value of [0, 1.5, 2147483648]) {
    try { runIsolated(() => "", { units: value }); console.log("units", value, "ran"); } catch (error) { console.log("units", value, error instanceof RangeError); }
}
console.log(runIsolated(() => "a", { units: 2147483647 }));
//= heap 0 true
//= heap 1.5 true
//= heap 2147483648 true
//= units 0 true
//= units 1.5 true
//= units 2147483648 true
//= a

//# alone sends the text to the caller of the isolate it runs in, waits, and returns what `onRequest` returned
console.log(runIsolated(() => { const answer: string = request("size"); return "got " + answer; }, { onRequest: q => { console.log("asked: " + q); return "5"; } }));
//= asked: size
//= got 5

//# alone Requests waiting in different async functions each get their own answer.
async function ask(n: number): Promise<string> { return request("" + n); }
async function several(): Promise<string> { return (await Promise.all([ask(1), ask(2), ask(3)])).join(" "); }
console.log(runIsolated(() => several(), { onRequest: q => "x" + q }));
//= x1 x2 x3

//# alone `onRequest` runs in the caller's isolate, with the caller's grants and module state
let answered = 0;
const text = runIsolated(() => request("q"), { onRequest: q => { console.log("caller sees " + q); answered++; return "" + answered; } });
console.log(text, answered);
//= caller sees q
//= 1 1

//# alone one request at a time for each call of `runIsolated`
const seen: string[] = [];
async function ask(n: number): Promise<string> { return request("" + n); }
const text = runIsolated(async () => (await Promise.all([ask(1), ask(2)])).join(" "), {
    onRequest: q => { seen.push("start " + q); const made = runIsolated(() => "a"); seen.push("end " + q); return made; },
});
console.log(seen.join(" "));
console.log(text);
//= start 1 end 1 start 2 end 2
//= a a

//# level 3 alone `runIsolated` throws an `Error` whose message is the child's, or the trap's name when it has none
function fail(): string { throw new Error("broken"); }
function outOfBounds(): string { const list = [1]; return "" + list[5]; }
function spin(): string { let n = 0; while (n >= 0) n++; return ""; }
function message(run: () => string): string { try { return run(); } catch (error) { return error instanceof Error ? error.message : "?"; } }
console.log("error: " + message(() => runIsolated(() => fail())));
console.log("trap without a message: " + (message(() => runIsolated(() => outOfBounds())) !== "?"));
console.log("limit: " + (message(() => runIsolated(() => spin(), { units: 100000 })) !== "?"));
//= error: broken
//= trap without a message: true
//= limit: true

//# alone The error's class and fields do not cross.
class Coded extends Error { code = 7; }
function fail(): string { throw new Coded("broken"); }
try { runIsolated(() => fail()); } catch (error) { if (error instanceof Error) console.log(error.message === "broken", error instanceof Coded, error.name); }
//= true false Error

//# alone The caller waits without returning to its own caller.
const seen: string[] = [];
function inner(): void { seen.push(runIsolated(() => "child")); seen.push("done"); }
inner();
seen.push("after");
console.log(seen.join(" "));
//= child done after

//# alone Its other async functions run meanwhile.
const seen: string[] = [];
function count(): string { let n = 0; while (n < 5000000) n++; return ""; }
async function other(): Promise<void> { for (let i = 0; i < 20; i++) await Promise.resolve(); seen.push("other"); }
const running = other();
runIsolated(() => count());
seen.push("returned");
await running;
console.log(seen.join(" "));
//= other returned

//# alone In an async function, too, the caller waits, however long the child runs
const seen: string[] = [];
function count(n: number): string { let i = 0; while (i < n) i++; return "child"; }
async function f(n: number): Promise<void> { seen.push(runIsolated(() => count(n))); seen.push("in"); await Promise.resolve(); seen.push("later"); }
for (const n of [1, 3000000]) { const p = f(n); seen.push("after"); await p; }
console.log(seen.join(" "));
//= child in after later child in after later

//# alone The wait reaches every caller, a call in a function between them and the answers to requests included
const seen: string[] = [];
function count(n: number): string { let i = 0; while (i < n) i++; return "c"; }
function sync(): string { return runIsolated(() => request("q") + count(2000000), { onRequest: q => { seen.push("asked " + q); return "r"; } }); }
async function inner(): Promise<void> { seen.push(sync()); seen.push("in"); }
async function outer(): Promise<void> { seen.push("start"); const p = inner(); seen.push("outer"); await p; seen.push("end"); }
const p = outer();
seen.push("main");
await p;
console.log(seen.join(" "));
//= start asked q rc in outer main end

//# alone A function that has waited before keeps nobody, others run meanwhile, and an error leaves by the promise
const seen: string[] = [];
function count(n: number): string { let i = 0; while (i < n) i++; return "c"; }
async function bad(): Promise<string> { return runIsolated(() => { count(2000000); throw new Error("no"); }); }
async function late(): Promise<void> { await Promise.resolve(); seen.push("late"); }
const l = late();
const b = bad();
seen.push("main");
try { await b; } catch (e) { if (e instanceof Error) seen.push(e.message); }
await l;
async function waited(): Promise<void> { await Promise.resolve(); runIsolated(() => count(2000000)); seen.push("waited"); }
const w = waited();
await Promise.resolve();
await Promise.resolve();
seen.push("on");
await w;
console.log(seen.join(" "), (await Promise.all([1, 2, 3].map(async i => runIsolated(() => String(i) + count(100000))))).join());
//= late main no on waited 1c,2c,3c

//# alone A request in an async function of the child waits for its answer too
console.log(runIsolated(async () => {
    const seen: string[] = [];
    const ask = async (): Promise<void> => { seen.push(request("x")); };
    const p = ask();
    seen.push("after");
    await p;
    return seen.join(" ");
}, { onRequest: q => q + q }));
//= xx after

//# A program's own declaration of either name is the program's.
function request(n: number): string { return "mine " + n; }
function runIsolated(): string { return "mine"; }
console.log(request(1));
console.log(runIsolated());
//= mine 1
//= mine

//# alone isolate, a module function that reads a variable of the program file fails in the child
const size = 5;
function read(): number { return size; }
try { console.log(runIsolated(() => "" + read())); } catch (error) { if (error instanceof Error) console.log(error.message === "main.ts:2:34: 'size' is read before its declaration has run (FirstValue)"); }
//= true

//# alone isolate, an option that is undefined counts as left out
const none: string[] | undefined = 1 < 2 ? undefined : ["console"];
const limit: number | undefined = 1 < 2 ? undefined : 1;
console.log(runIsolated(() => "a", { grants: none, heapBytes: limit, units: limit }));
//= a

//# alone isolate, a spread in the options is refused
const base = { units: 100000 };
console.log(runIsolated(() => "a", { ...base }));
//! isolated-options
