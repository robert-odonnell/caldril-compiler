// spec: TS-PATTERN-005(2), TS-ARRAY-004(5)
async function list(first: boolean): Promise<(string | number)[]> {
    return first ? [1] : ["a"];
}
const a = await list(true), b = await list(false);
a.push("z");
b.push(2);
console.log(a.join(), b.join());
// > 1,z a,2
interface Entry { key: string }
function copy(entries: readonly Entry[]): Entry[] { return entries.slice(1); }
const rows: Entry[] = [{ key: "a" }, { key: "b" }];
const some = copy(rows);
some.push({ key: "c" });
console.log(rows.length, some.length, some[0] === rows[1]);
// > 2 2 true
