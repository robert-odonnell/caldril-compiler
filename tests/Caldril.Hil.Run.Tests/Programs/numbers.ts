console.log(Math.max(...[1,3,2]), Math.round(-0.5), Math.round(-2.5), Math.imul(-1,2));
console.log(Number.isFinite("3"), isFinite("3"), isNaN(""), Number.isInteger(1.1));
console.log((1.25).toFixed(1), (2.55).toFixed(1), parseInt("0xff!"), parseFloat(" -1e3x"));
console.log((255).toString(16), BigInt.asIntN(8,255n), 0x10n * 2n, Number("0b101"));
// > 3 -0 -2 -2
// > false true false false
// > 1.3 2.5 255 -1000
// > ff -1n 32n 5
