// spec: TS-ASSIGN-011(9)
const holder: { a: number[] | string[]; b?: boolean[] | string[] | null } = { a: [], b: [] };
holder.a = [];
holder.b = null;
console.log(holder.a.length, holder.b === null);
// > 0 true
