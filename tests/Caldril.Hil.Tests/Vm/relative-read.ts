// spec: OPCODE-010(3)
class Row { constructor(readonly code: number) {} }
const rows = [new Row(7), new Row(9)];
function read(k: number): number {
    const row = rows.at(k);
    if (row === undefined) return -1;
    return row.code;
}
console.log(read(-1.9), read(-0.9), read(1.9), read(-3), read(2));
// > 9 7 9 -1 -1
console.log(read(NaN), read(Infinity), read(-Infinity));
// > 7 -1 -1
const values: (string | null)[] = ["a", null];
console.log(values.at(-1) === null, values.at(-3) === undefined);
// > true true
let i = 0;
console.log([5, 6].at(i++), i, [true].at(i));
// > 5 1 undefined
