// spec: TS-PATTERN-013(9)
interface Entry { a?: { n: number }; b: { n: number }; }
function keep(t: Entry) { return t; }
function run(x: boolean) {
    const r = keep({ a: { n: 5 }, ...(x ? { a: undefined } : {}), b: { n: 4 } });
    console.log("a" in r, r.a?.n);
}
run(true);
run(false);
// > true undefined
// > true 5
