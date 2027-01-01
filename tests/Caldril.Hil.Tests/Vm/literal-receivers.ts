// spec: TS-CLASS-028(5)
function make(delta: number) {
    return { n: 1, move(v: number) { this.n += v + delta; return this.n; } };
}
const left = make(2);
const right = { ...left, n: 10 };
console.log(left.move(1), right.move(2), left.n, right.n);
// > 4 14 4 14
function advance(point: { move(v: number): number }) { return point.move(3); }
console.log(advance(right), left.move === right.move);
// > 19 true
