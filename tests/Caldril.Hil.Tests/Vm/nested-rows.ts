// spec: TS-ARRAY-015(16)
const a = { n: 2, label: "a" };
function get(v: { n: number; label: string } = a) { return v; }
const rows = [{ k: 2, v: get() }, { k: 1, v: a }];
rows.sort((x, y) => x.k - y.k);
console.log(rows[0].v);
// > { n: 2, label: "a" }
