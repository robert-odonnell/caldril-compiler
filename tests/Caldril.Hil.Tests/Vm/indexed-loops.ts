// spec: TS-ITERATION-001(40), TS-ITERATION-007(11)
const rows = [4, 8];
for (const [i, row] of rows.entries()) {
    console.log(i, row);
    if (i === 0) rows.push(12);
}
for (const k of rows.keys()) console.log(k);
for (const c of "a𝄞b"[Symbol.iterator]()) {
    if (c === "a") continue;
    console.log(c, c.length);
}
const bytes = new Uint8Array([3, 6]);
for (const b of bytes) { bytes[1] = 7; console.log(b); }
// > 0 4
// > 1 8
// > 2 12
// > 0
// > 1
// > 2
// > 𝄞 2
// > b 1
// > 3
// > 7
