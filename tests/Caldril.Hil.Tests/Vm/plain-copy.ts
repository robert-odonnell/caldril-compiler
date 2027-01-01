// spec: TS-PATTERN-004(4)
function copy(n: number) {
    const item = { amount: n, tag: "first" };
    return { id: n + 1, ...item };
}
const row = copy(7);
console.log(Object.keys(row).join(","), row.id, row.amount, row.tag);
// > id,amount,tag 8 7 first
function extra() {
    const source = { tag: "second", hidden: 4 };
    const short: { tag: string } = source;
    return { id: 1, ...short };
}
console.log(Object.keys(extra()).join(","));
// > id,tag,hidden
