// spec: TS-LIBRARY-001(16), INTRINSIC-011(2)
const bad = String.fromCharCode(0xd800);
try { console.log(encodeURI(bad)); }
catch (e) { if (e instanceof URIError) console.log(e.message); }
const encode = encodeURIComponent;
try { console.log(encode(bad)); }
catch (e) { if (e instanceof URIError) console.log(e.message); }
console.log(encode("😀"));
for (const bits of [1.9, -1, -0.2, NaN, Infinity]) {
    try { console.log(BigInt.asUintN(bits, -1n)); }
    catch (e) { if (e instanceof RangeError) console.log(e.message); }
}
// > URI malformed
// > URI malformed
// > %F0%9F%98%80
// > 1n
// > Invalid index
// > 0n
// > 0n
// > Invalid index
