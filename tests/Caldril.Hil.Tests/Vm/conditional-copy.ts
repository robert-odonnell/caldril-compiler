// spec: TS-PATTERN-013(9)
function make(x: number) {
    const o: { a?: number; b: number } = { b: 1, ...(x === 1 ? { a: 2 } : x === 2 ? { a: undefined } : null) };
    console.log(o.a ?? "-", o.b, Object.keys(o).join());
}
make(1);
make(2);
make(3);
// > 2 1 b,a
// > - 1 b,a
// > - 1 b
export {};
