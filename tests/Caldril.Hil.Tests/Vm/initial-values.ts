// spec: TS-ASSIGN-014(1), TS-ASSIGN-014(4)
let saved: number | undefined;
function read(): number { return saved ?? 0; }
const early = read();
saved = 1;
console.log(early, read());
for (let i = 0; i < 2; i++) {
    let current: number | undefined;
    console.log(current ?? -1);
    current = i;
}
function tuple([v = 1]: [number?]) { return v; }
const table: { [key: string]: number } = { a: 1 };
console.log(tuple([]), tuple([0]), table["b"] ?? 7);
type Joined = { [K in "a" | "b" as "value"]: K extends "a" ? number : string };
const row: Joined = { value: 1 };
console.log(row.value);
row.value = "ok";
console.log(row.value);
interface Link { value: number; next?: Link; }
function next(link: Link) { return link.next?.value; }
console.log(next({ value: 1, next: { value: 2 } }));
// > 0 1
// > -1
// > -1
// > 1 0 7
// > 1
// > ok
// > 2
