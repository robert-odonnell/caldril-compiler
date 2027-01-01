// spec: INTRINSIC-011(2), TS-NUMBER-007(4)
let n = 1n;
for (let i = 0; i < 8; ++i) n = 2n * n + 1n;
console.log(n.toString(), (n / 2n).toString(), n % 2n === 1n);
console.log((-255).toString(16), (9007199254740991).toString(16));
try { console.log(n / 0n); } catch (e) { console.log(e instanceof RangeError); }
// > 511 255 true
// > -ff 1fffffffffffff
// > true
