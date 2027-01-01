function resolve(x: number | Promise<number> | undefined): Promise<number | undefined> {
    return Promise.resolve(x);
}
const p = Promise.resolve(5);
console.log(resolve(p) === p, await resolve(3), await resolve(p), await resolve(undefined));
// > true 3 5 undefined
const xs = [4, 5, 6];
console.log(xs.with(-2, 7).join(), xs.join());
try { console.log(xs.with(3, 0)); }
catch (e) { if (e instanceof RangeError) console.log(e.message); }
// > 4,7,6 4,5,6
// > Invalid index
