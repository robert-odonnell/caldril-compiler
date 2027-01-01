// spec: TS-ARRAY-012(5)
const sizes = new Map<string, number>([["a", 4], ["b", 5]]);
console.log(Array.from(sizes, ([key, n], i) => {
    if (i === 0) sizes.set("c", 6);
    return key + (n + i);
}).join());
// > a4,b6,c8
console.log(Array.from(new Set([5, 2, 2]), (x, i) => x + i).join());
// > 5,3
console.log(Uint8Array.from({length: 3}, (_, i) => i + 255).join());
// > 255,0,1
