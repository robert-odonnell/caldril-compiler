// spec: INTRINSIC-011(2)
const wide = 0x20000000000003n;
console.log(typeof wide, wide + 1n, Number(wide), wide > 9007199254740992);
// > bigint 9007199254740996n 9007199254740996 true
console.log(BigInt.asIntN(8, 255n), (~0n).toString(), (2n ** 12n).toString(16));
// > -1n -1 1000
console.log(parseInt("20000000000003trailing", 16), Number.parseInt("-0x20000000000001"));
// > 9007199254740996 -9007199254740992
try { BigInt("12x"); } catch (e) { console.log(e instanceof SyntaxError); }
// > true
console.log(["3", "7"].map(Number).join(), ["10", "10", "10"].map(parseInt).join());
// > 3,7 10,NaN,2
let step = 1n;
console.log(step++, --step);
// > 1n 1n
console.log((1e21).toFixed(1));
// > 1e+21
