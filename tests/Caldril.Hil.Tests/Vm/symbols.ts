// spec: TS-TOKEN-006(11)
function fresh(s: string): symbol { return Symbol(s); }
function kind(x: unknown): string { return typeof x; }
const one = fresh("key");
const two = fresh("key");
console.log(one, String(two), one === two, one === one, kind(one), kind({}));
console.log(Symbol().description === undefined, Symbol("").description === "");
const known: symbol = Symbol.iterator;
console.log(known, known === Symbol.iterator, known === fresh("Symbol.iterator"));
const shared = Symbol.for("key");
console.log(shared === Symbol.for("key"), shared === one, Symbol.keyFor(shared), Symbol.keyFor(one), Symbol.keyFor(Symbol()));
console.log([one, two], one.toString(), one.valueOf() === one);
// > Symbol(key) Symbol(key) false true symbol object
// > true true
// > Symbol(Symbol.iterator) true false
// > true false key undefined undefined
// > [Symbol(key), Symbol(key)] Symbol(key) true
