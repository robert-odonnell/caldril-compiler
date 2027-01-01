// What console.log writes, which is what the VM writes.
class Dog { name = "rex"; toy?: Dog; bark(): void {} }
class Loud extends Dog { override toString(): string { return "loud"; } }
function* steps() { yield 1; }
console.log(new Dog(), [new Loud()], class {}, Dog, () => 1, new (class { y = 2; })());
console.log(new Map([[1, "a"]]), new Set(["x"]), new Map(), new WeakMap(), Promise.resolve(1), steps(), steps().next());
console.log(new Date(5), new Uint8Array(2), new ArrayBuffer(8), new Error("bad"), { e: new RangeError("r"), "a-b": 1, s: "q\"" }, [[[[[1]]]]], /a/g);
console.log(Math.hypot(0.1, 0.2, 0.3) === 0.37416573867739417, Math.hypot(1e200, 1e200) < Infinity);
// > Dog { name: "rex", toy: undefined } [loud] [class] [class Dog] [Function] class { y: 2 }
// > Map(1) { 1 => "a" } Set(1) { "x" } Map(0) {} [WeakMap] [Promise] [Iterator] { value: 1, done: false }
// > 1970-01-01T00:00:00.005Z Uint8Array(2) [0, 0] ArrayBuffer(8) Error: bad { e: RangeError: r, "a-b": 1, s: "q\"" } [[[[[...]]]]] /a/g
// > true true
