// spec: TS-ASSIGN-006(4), TS-COLLECTION-001(32)
function now() {
    let x: number | undefined = undefined;
    const set = () => { x = 7; };
    set();
    console.log(x ?? "none", x === undefined);
}
now();
const map: Record<string, string> = {};
function length(n: number | undefined = map["a"]?.length) { return n ?? 0; }
console.log(length());
map["a"] = "ab";
console.log(length());
function* two(): Generator<number, number, number> { yield 1; return 2; }
const g = two();
console.log(g.next().value, g.next().value, g.next().value === undefined);
const empty: Record<string,string> = {};
console.log(empty["x"] || empty["y"] || "default");
function tag(x: number | undefined): string { return x === undefined ? "-" : "number"; }
console.log(tag(new Array<number | undefined>(2)[1]));
function isLeft(text: string): text is "left" { return true; }
function print(text: string) { if (isLeft(text)) console.log("tested"); console.log(text); }
print("right");
const log = () => void console.log("discard");
console.log(log());
// > 7 false
// > 0
// > 2
// > 1 2 true
// > default
// > -
// > tested
// > right
// > discard
// > undefined
