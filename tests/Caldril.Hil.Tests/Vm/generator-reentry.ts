// spec: TS-ITERATION-001(11)
function* active(): Generator<number, number, unknown> {
    reenter();
    yield 2;
    return 3;
}
function reenter() {
    try { it.next(); }
    catch (error) { console.log(error instanceof TypeError); }
}
const it = active();
console.log(it.next().value);
console.log(it.next().value, it.next().done);
function* held(): Generator<number> {
    const { n, read }: { n: number, read: () => number } = { n: 1, read: (): number => n };
    yield read();
}
for (const v of held()) console.log(v);
// > true
// > 2
// > 3 true
// > 1
