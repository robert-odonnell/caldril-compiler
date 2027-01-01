// spec: TS-PATTERN-004(4)
interface Located { line: number }
interface Row extends Located { id: string }
interface Entry extends Row { total: number }
const rows: Entry[] = [];
function enter(row: Row) {
    rows.push({ ...row, total: row.line * 2 });
}
function make(): Row { return { line: 2, id: "a" }; }
enter(make());
const other = { id: "b", hidden: 42, line: 3 };
enter(other);
for (const row of rows) console.log(Object.keys(row).join(), row.total);
// > line,id,total 4
// > id,hidden,line,total 6
