// spec: TS-PATTERN-004(4)
interface Row { key: string; amount: number }
function copy(row: Row) {
    const next = { ...row, total: row.amount * 2 };
    console.log(Object.keys(next).join(), next.total);
}
const first = { key: "a", amount: 2 };
const other = { amount: 3, extra: "x", key: "b" };
copy(first);
copy(other);
copy(first);
// > key,amount,total 4
// > amount,extra,key,total 6
// > key,amount,total 4
