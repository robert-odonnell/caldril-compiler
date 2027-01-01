// spec: TS-PATTERN-025(8), TS-NUMBER-001(2), TS-OBJECT-002(12), TS-VALUE-001(26)
class A { static n = 2; static tag = "a"; }
class B { static n = 3; static tag = "b"; }
function select(a: boolean) { return { id: 1, ...(a ? A : B) }; }
const chosen = select(true);
A.n++;
console.log(chosen.n, select(false).tag, Object.keys(chosen).join());
function part(value: string | string[]) {
    console.log(value.slice(1).length, value.indexOf("b"), value.at(-1));
}
part("ab");
part(["a", "b"]);
const cells: Record<string, number[]> = {};
const row: { n: number | undefined } = { n: cells.x && cells.y && cells.y.length };
console.log(+"0x20", +true, row.n);
// > 2 b id,n,tag
// > 1 1 b
// > 1 1 b
// > 32 1 undefined
export {};
