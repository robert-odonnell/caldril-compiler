// spec: TS-REGEXP-010(2)
function identical(a: unknown, b: unknown) {
    return a === b && Object.is(a, b);
}
const found = /a/.exec("cat");
if (found) {
    const alias: string[] = found;
    const other = /a/.exec("cat");
    console.log(found === alias, Object.is(alias, found), identical(alias, found), alias !== other);
    alias[0] = "x";
    console.log(found.index, found[0]);
}
// > true true true true
// > 1 x
const result = /x/.exec("x")!;
const a: string[] = result;
console.log(a === result, Object.is(a, result));
// > true true

// spec: TS-ASSIGN-011(9)
type Choice = { kind: "text", text: string } | { kind: "count", count: number };
interface Row { choice: Choice }
function blank(): Row { return {choice: { kind: "text", text: "" }}; }
const row = blank();
row.choice = {kind: "count", count: 8};
console.log(row.choice.count);
// > 8

// spec: TS-REGEXP-010(2). The optional group participated.
const all = /(?<letter>a)(b)?/.exec("ab")!;
const names: string[] = all;
names[0] = "z";
console.log(names === all, all[0], all[2]);
// > true z b
