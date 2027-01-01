// spec: TS-NUMBER-007(4), TS-LIBRARY-001(16)
console.log((0.1).toString(3), (1.25).toString(3), (1e24).toString(7));
console.log(["a b"].map(encodeURIComponent).join());
console.log(Array.from(new Uint8Array([9, 7])).join());
// > 0.0022002200220022002200220022002201 1.020202020202020202020202020202021 21134501161546523613000000000
// > a%20b
// > 9,7
