// spec: TS-BYTES-002(13), TS-ITERATION-001(40)
const input = { length: 2, 0: 1, 1: 2 };
const bytes = Uint8Array.from(input, (value, i) => {
    if (i === 0) { input[1] = 9; input.length = 1; }
    return value + i;
});
console.log(bytes.join());
// > 1,10
const cursor = bytes.entries();
for (const [i, n] of cursor) {
    console.log(i, n);
    bytes[1] = 5;
}
// > 0 1
// > 1 5
console.log([...bytes.keys()].join(), [...bytes.values()].join());
console.log([...[7, 8][Symbol.iterator]()].join());
// > 0,1 1,5
// > 7,8
const set = new Set([2, 4]);
console.log(Uint8Array.from(set, (n, i) => { set.add(6); return n + i; }).join());
console.log(Int16Array.from(set.values()).join());
// > 2,5
// > 2,4,6
