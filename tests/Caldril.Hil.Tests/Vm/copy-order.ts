// spec: TS-PATTERN-004(4)
interface Row { name: string; detail?: string; cost?: number }
function row(i: number): Row {
    const extra = i === 0 ? { detail: "d" } : i === 1 ? { cost: 2 } : {};
    return { name: "item", ...extra };
}
for (const i of [0, 1, 2]) console.log(Object.keys(row(i)).join());
// > name,detail
// > name,cost
// > name
export {};
