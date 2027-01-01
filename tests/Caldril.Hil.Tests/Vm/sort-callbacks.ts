// spec: TSD-045, INTRINSIC-013(5)
const a = [undefined, 1];
let calls = 0;
console.log(a.sort(() => ++calls).join(), calls);
const b = [2, undefined, 1, null];
const c = b.toSorted((x, y) => {
    if (x === undefined || y === undefined) throw new Error("unexpected comparison");
    return (x ?? 0) - (y ?? 0);
});
console.log(c.join(), c[0] === null, b.join());
const log = (x: number, y: number) => { console.log(x, y); return x - y; };
console.log([3, 2, 1].sort(log).join());
console.log(new Int32Array([3, 2, 1]).toSorted(log).join());
const changing = [2, 1];
changing.sort((x, y) => { changing.pop(); return x - y; });
console.log(changing.join());
// > 1, 0
// > ,1,2, true 2,,1,
// > 2 1
// > 3 1
// > 3 2
// > 1,2,3
// > 2 1
// > 3 1
// > 3 2
// > 1,2,3
// > 1,2
