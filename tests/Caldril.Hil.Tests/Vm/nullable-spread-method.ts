// spec: TS-PATTERN-013(9)
function make(a: number) { return { a }; }
function copy(have: boolean) {
    const r: { a?: number; b: number; c: number } = { b: 1, ...(have ? make(3) : null), c: make(4).a };
    console.log(r.a ?? "-", r.b);
}
copy(false);
copy(true);
// > - 1
// > 3 1
