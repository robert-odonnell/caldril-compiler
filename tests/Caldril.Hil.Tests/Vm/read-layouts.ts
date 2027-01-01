// spec: TS-ASSIGN-024(10), TS-TOKEN-006(11)
function member<T extends { n: number }>(row: T) { return row.n; }
const a = { n: 1, y: 9 };
const b = { y: 7, n: 2 };
const c = { get n() { return b.n + 1; } };
console.log(member(a), member(b), member(c));
b.n = 4;
console.log(member(b), member(a), member(c));
// > 1 2 3
// > 4 1 5
