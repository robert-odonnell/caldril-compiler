// spec: TS-RECORD-003(3)
const rows: [string, number][] = [["z", 1], ["2", 4], ["a", 3], ["z", 5]];
const found = Object.fromEntries(rows);
rows[0][1] = 9;
console.log(Object.keys(found).join(), Object.values(found).join(), found.z);
// > 2,z,a 4,5,3 5
const items = new Map<string, number>([["x", 4], ["y", 7]]);
console.log(Object.fromEntries(items).x);
// > 4
