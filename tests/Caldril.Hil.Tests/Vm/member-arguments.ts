// spec: TS-STATIC-010(6), TS-ARRAY-012(1), INTRINSIC-013(5)
const out: Pick<Console, "log"> = { log: (...xs: unknown[]) => console.log(xs.length) };
out.log();
out.log(1);
out.log("two", true);
const middle = Uint8Array.of(3, 4);
console.log(Uint8Array.of(257, ...middle, -1).join());
console.log(Array.of(2, ...middle, 5).join());
// > 0
// > 1
// > 2
// > 1,3,4,255
// > 2,3,4,5
export {};
