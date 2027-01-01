let i = 0;
const o = { [Symbol.toPrimitive](hint:string) { console.log(hint); return i++; } };
console.log(Number(o), String(o), o == 2);
console.log(Object.prototype.toString.call("x"), Object.prototype.toString.call(1));
class Mine extends Error { constructor() { super("message", {cause: 1}) } }
const err = new Mine();
console.log(err instanceof Mine, err instanceof Error, err.cause, String(err));
// > number
// > string
// > default
// > 0 1 true
// > [object String] [object Number]
// > true true 1 Error: message
