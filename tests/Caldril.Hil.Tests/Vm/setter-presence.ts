// spec: TS-RECORD-004(15), TS-RECORD-004(27)
interface Row { id: string; a?: string; b?: string; last?: string }
function show(row: Row) {
    console.log(Object.keys(row).join(), "last" in row, row.last);
}
function fill(row: Row) {
    show(row);
    row.b = "first";
    row.last = undefined;
    show(row);
    row.a = "second";
    row.last = "present";
    show(row);
    row.last = undefined;
    show(row);
}
fill({ id: "row" });
// > id false undefined
// > id,b,last true undefined
// > id,b,last,a true present
// > id,b,last,a true undefined
