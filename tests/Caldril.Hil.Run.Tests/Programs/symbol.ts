const x = Symbol("a"), y = Symbol.for("a");
console.log(x === y, y === Symbol.for("a"), Symbol.keyFor(y), x.description);
console.log({ [x]: 1, [y]: 2, a: 3 });
// > false true a a
// > { a: 3, [Symbol(a)]: 1, [Symbol(a)]: 2 }
